# Operations Runbook — Bank Sync

## 1. Sync Failing for an Account

**Symptoms:** `SyncJob.Status = 'failed'`, `BankAccount.SyncStatus = 'failed'`

**Steps:**
1. Check `sync_jobs` table for `error_message` and `error_code`.
2. If `error_code = 'MONOBANK_RATE_LIMITED'`, `MONOBANK_SERVER_ERROR`, `MONOBANK_UNAVAILABLE` / `TRUELAYER_UNAVAILABLE` (network or timeout), or a TrueLayer 429/5xx: the provider is throttling or down. These are classified transient from the typed exception (`ScheduledSyncService.Classify`): the account is not marked failed and no alert fires. Wait and let the next scheduled cycle retry (each provider call already retried transient failures inline - the shared resilience pipeline, `ProviderHttpResilience`, and Monobank's `Retry-After`-aware one, `MonobankResilience` - so what reaches the account has outlasted those; the scheduled cycle is the retry). A failure that is not transient is retried the same way the first time; once the account's next sync fails too, it keeps its code in `LastSyncError` (Monobank also its status), marks the account failed and alerts the user. A parse error (`*_PARSE_ERROR`) is ours: it never marks the account failed or alerts anyone, so look for it in the logs.
3. If `error_code = 'ITEM_LOGIN_REQUIRED'`: User must re-link (expired TrueLayer consent or revoked Monobank token). Account status = `reauth_required`. Notify user. The account is parked only once a later attempt is refused too, in shadow mode as well: a first refusal leaves it `active` with no alert and the next 30-min cycle confirms or clears it (`Connection health (shadow): … credential …` on the first). The same holds for a TrueLayer consent account discovery finds refused (it stays `LINKED` until the next pass is refused too), for Binance, Revolut X and the IBKR shadow streak, and for an Inzhur session (it flips to `reauth_required` only when a later keep-alive or daily read is refused as well).
4. If `error_code = 'DATABASE_ERROR'`: Check DB connectivity. Run `SELECT 1` against PostgreSQL.
5. `error_code = 'STALE_JOB_REAPED'` on a `sync_jobs` row: a sync was orphaned by a restart or crash and reaped by the `StaleSyncReaperJob` startup sweep (it no longer runs on a schedule; a sync is claimed atomically, so a hung-but-alive sync holds its account until the next restart). The account returns to `active` with no error (not a provider failure); the next cycle re-runs it. No action.
6. IBKR Flex (`IBKRFlexCredentials.LastError`): the daily Flex sync and the dashboard-triggered backfill record any failure there, and as `ibkr-flex` is in `ConnectionHealth:ActiveProviders` the connection-health policy drives its sync-failure alert (a refused token, such as 1012 "Token has expired", escalates only when the early re-check an hour later is refused too; a sustained outage raises the Failing alert; a success resolves it). One failed request is never told, on any provider the policy drives: a credential refusal waits for a probe or a later run to be refused as well. Check the column if trades stop updating. The scheduled IBKR, IBKR Flex, Binance and Revolut X syncs also pause for a credential whose connection health is ActionRequired (the log line `Skipping the scheduled <provider> sync … next run at …` names the next probe): one scheduled run a day, timed from `Health_LastFailureAt`, probes it, and a success clears ActionRequired without a reconnect. Reconnecting the credential lifts the pause at once. For a provider in `ConnectionHealth:ActiveProviders` the same pause holds a Dormant connection (failing for 7 days) to one scheduled run a day, timed from `Health_LastFailureAt` (bank accounts log `SYNC_DORMANT`), and the `connection-health-probe` Hangfire job (every 30 min, at :07 and :37) probes suspect and Dormant connections with the provider's cheap authenticated call, at most once per connection per 30 min: a failed probe of a suspect credential (log line `Connection health probe: … failed its probe`) makes it ActionRequired and sends the reconnect ask, a successful one clears the suspicion (and, for a connection that is not Dormant, resolves the alert); a successful probe never heals a Dormant connection, only the slowed scheduled run's own success does; a shadow provider only logs `Connection health (shadow): … would …` / `… is due a … probe`. A provider that names a wait (a 429's `Retry-After`) sets `Health_NotBefore`: scheduled runs for that connection skip until then (the time the provider named, as given), and a Flex statement that is not ready yet (1003) is retried every 2 h until the next daily run, without counting as a failure for 48 h after the last success (after the credential was connected, until its first one); any other counted failure of a transient kind on the daily Flex run (including a credential refusal not yet confirmed, such as 1012 or 1020) is looked at again 1 h later and then 4 h after that (`ConnectionHealth:Sources:ibkr-flex:EarlyRechecks`; the log line `IBKR Flex sync failed … checking again in …` names it), so an outage reaches the alert within hours rather than on the third day. None follows a rate limit, a not-ready answer, a pause, a success, or a failure that leaves the connection Failing (the alert is out; the next daily run picks up a recovery).
7. MCP `get_sync_health` reports `reauth_required` accounts and EXPIRED TrueLayer connections as "error" (closed accounts are skipped; an expired connection counts only if it has no accounts at all or still has a live, unclosed one - not when all its accounts were removed or closed). For a provider in `ConnectionHealth:ActiveProviders` it reads the stored connection health instead and adds a `health` field (`healthy`, `retrying`, `reconnect_needed`, `dormant`): only Failing, ActionRequired and Dormant read as "error". The MCP host has its own copy of the switch (`backend/src/FinanceSentry.Mcp/appsettings.json`), which must list the same providers as the API's (`ConnectionHealthConfigParityTests` fails otherwise): flip a provider in both. It also lists the external data sources beside the accounts (`kind: data_source`; `sec-edgar` reports the ticker→CIK map: `stale` = the refresh is failing but an older copy is served for up to 7 days, `unavailable` = no usable map, so every fundamentals and filings read fails with `map_unavailable` and the thesis monitor marks its fundamentals triggers `INFRA_BLIND` and alerts). The map refreshes every 24 h, retries three times with backoff, and logs every failed refresh at error level (`EDGAR ticker->CIK map refresh failed`); there is nothing to restart, it recovers on the next refresh after SEC answers again.
8. A sync judged failing (the connection-health policy's Failing, ActionRequired or Dormant, for any provider, in shadow mode too; one failed request, a refused credential included, never is) is reported to the shared error tracker as one event per account and failure class. The event's fingerprint is `sync-failure:<provider>:<account kind>:<row id>:<failure class>`, so the first one opens a tracker issue and each later failure of the same account and class adds an occurrence to it. It carries the provider, account kind, failure class, a provider code that passed a digit check (otherwise `withheld`), the health state, the failure count and the sync streak, never an exception message or account number. A bank connection is reported once, not once per account. Reporting needs `Sentry__Dsn` (`API_ERRORS_DSN`); blank turns it off. It runs as the Hangfire job `SyncFailureIssueJob`, retried over about seven hours, so a failed job there means the streak read failed (database down), not the tracker; the SDK queues and sends in the background. Resolve the issue in the tracker when fixed; a failure after that reopens it. No GitHub call is made and no GitHub token is held. A data source that reads `stale` or `unavailable` (item 7, the SEC ticker map today) after two failed refreshes in a row is reported the same way: fingerprint `data-source-failure:<source>`, title `Data source failing: <source>`, and an occurrence when it turns unavailable or fails again after a recovery. The Hangfire job `data-source-issues` (every 15 min, no retries) reads the sources held in the API process and reports a moment once per process start. The MCP host holds its own SEC ticker map: its HTTP process scans it on the same 15-minute period (a stdio session does not) and reports it under `data-source-failure:<source>@finance-sentry-mcp`, titled `Data source failing: <source> in finance-sentry-mcp`, through its own `Sentry__Dsn`. A failed scan there is logged (`Data source issue scan failed`) and the next one retries it. The event holds the source, the process, state and failure count, never the error text, which that process's error log has (`EDGAR ticker->CIK map refresh failed`).
9. Manually trigger re-sync once root cause resolved:
   ```
   POST /api/accounts/{accountId}/sync?userId={userId}
   ```
9. After changing an account's synced data by hand (a repair verb, rows written directly), record it: `scripts/record-data-fix.sh <subject id>...`, each id as `GET /api/v1/sync-streaks` names it. A manual data fix ends the account's sync streak (VISION.md, Done measure 1); the owner reopening a retired account records its own.

## 2. High Error Rate (5xx)

**Symptoms:** Grafana alert, error rate > 1%

**Steps:**
1. Check Serilog/Application Insights for ERROR-level logs.
2. Common causes:
   - DB connection pool exhausted: increase `Max Pool Size` in connection string.
   - Provider API down: check TrueLayer / Monobank status pages. Affected syncs will fail until resolved. A request whose call to a provider could not connect at all (connection refused, name not resolved) answers `503 UPSTREAM_UNAVAILABLE`, except Enable Banking, whose client answers its own `503 ENABLEBANKING_UNAVAILABLE`.
   - Memory pressure: restart the API container (`docker compose -f docker/docker-compose.prod.yml --env-file docker/.env --env-file docker/.env.deploy restart api` — the prod compose file requires the hostname/edge values `deploy.sh` keeps in `docker/.env.deploy`; run it from the repo directory on the host). Prod containers carry `mem_limit` caps (values and 7-day-peak rationale live beside each service in `docker/docker-compose.prod.yml`); a container that keeps restarting with `OOMKilled=true` (`docker inspect <name> --format '{{.State.OOMKilled}}'`) has hit its cap — raise the cap there rather than restarting repeatedly.
3. If DB migration pending: run `dotnet ef database update`.

## 3. Slow Queries (> 100ms)

**Symptoms:** `EFQueryLoggerInterceptor` WARNING logs

**Steps:**
1. Identify slow query in logs (`SLOW QUERY [XXXms] SQL: ...`).
2. Run `EXPLAIN ANALYZE` on the query in PostgreSQL.
3. Common fixes:
   - Missing index: check `idx_transaction_account_active`, `idx_bank_account_user_id`.
   - N+1: use `Include()` / `Join()` instead of looping queries.
4. If N+1 suspected: look for `Potential N+1 detected: X DB round-trips` in logs.

## 4. Hangfire Jobs Not Running

**Symptoms:** Recurring jobs not appearing in Hangfire Dashboard

**Dashboard access:** in every environment (Development included) the dashboard serves only a signed-in account holding the
`ops.admin` permission (Owner role; policy `RequireOwner`); anyone else gets 401 (not signed in) or 403 (signed in,
without it) — there is no read-only view. To open it, sign in to the app, then go to `/hangfire` on
the same origin (`https://finance-sentry.<tailnet>.ts.net:4200/hangfire` or `:5001/hangfire`) — the
access-token cookie is sent with the navigation. On a 401 after a long break, reload the app once to
refresh the token and retry.

Who holds the role: at startup the API grants `Owner` to the account named by `Auth__OwnerEmail`
(prod: `AUTH_OWNER_EMAIL` in the deploy env; not a secret). With it unset, the role goes to the only
registered account, and only while nobody holds it — so once a second account exists, set
`AUTH_OWNER_EMAIL` explicitly. The seed only ever adds the role; to take it away, delete the row from
`auth."AspNetUserRoles"`. The API host rebuilds the principal from the account's current roles on every request
(`AccessTokenPrincipalLoader`, no cache), so a role change, lockout or People-page revoke applies to the next request.

**Smoke account:** production has password sign-in off (`Auth__PasswordLogin__Enabled`, fed by `AUTH_PASSWORD_LOGIN_ENABLED`, default `false`; see §11), so the post-deploy live smoke
(`frontend/e2e/live/smoke.spec.ts`) signs in through Logto as a dedicated Logto user by driving the real Logto sign-in page (`E2E_LIVE_LOGTO_EMAIL` /
`E2E_LIVE_LOGTO_PASSWORD` GitHub Actions secrets; Logto's password method is tenant-wide, so no per-app setting). It signs
in once per run (a serial describe sharing one page: each sign-in spends several requests of the anonymous 10-per-minute
rate-limit budget, so a second one inside the minute gets 429) and clicks Skip on the "create a passkey" page Logto shows
on that user's first sign-in (passkey sign-in is on tenant-wide), so it never binds a passkey. The API
seeds the matching finance-sentry account at startup from `Auth__SmokeAccount__Email` (prod: compose reads
`SMOKE_ACCOUNT_EMAIL`, which `deploy.yml` fills from `E2E_LIVE_LOGTO_EMAIL`): a passwordless Member marked with the
`seeded-account: smoke` user claim, plus one fake `seeded` bank account with a few transactions. The first Logto sign-in
with the same verified email links the account to the Logto identity (same as any invited person); a
marked account that still carries a password has it removed at startup. Email unset = no seed. It never touches an
account it did not create, is never granted Owner, is not shared with anyone, and its `seeded` account is excluded from
every cross-user read (`GetAllActiveUnscopedAsync`), so it gets no provider sync, snapshot, alert or external lookup from
any background job. A People-page revoke stays in effect; to retire it, revoke it there, disable the Logto user and delete
the two secrets. If Logto is down, restore Logto; §11 is the break-glass fallback.

**Rotating the smoke password** (after a leak, or to retire a value): on the VPS, with the Logto Management API app's
`LOGTO_M2M_APP_ID` / `LOGTO_M2M_APP_SECRET` in the environment and `gh` signed in with admin rights on this repository, run
`bash scripts/rotate-smoke-password.sh <lifekit-stack checkout>` (lifekit-stack's `scripts/identity/logto-admin.py`
with `set-password`). It reads the smoke email from the running `finance-sentry-api` container, generates one random
password, sets and verifies it in Logto, then writes the same value to `E2E_LIVE_LOGTO_PASSWORD`; the value is never
printed, stored on disk or passed as a command argument, so nobody reads it. Its exit status names the step that stopped
it (listed at the top of the script); a failed secret write after the Logto change is fixed by running it again. Rotate
only while `deploy.yml` calls a shared smoke workflow whose failed results cannot carry a smoke secret into an upload:
the browser writes them as the runner's user, a scrub drops every file holding the email or password, and the upload
runs only after that scrub succeeded (lifekit-hq/.github `smoke.yml` at v9.11.2 from 331f397, v4 from f7bc95a, v3
from 180b56e). An older one publishes the new password with the first failed smoke. A deploy run created before the
rotation keeps the old secret value and fails its sign-in; the first deploy created after it signing in proves both
sides hold the same value.

**Steps:**
1. Navigate to `/hangfire` in browser (see *Dashboard access* above).
2. Check server list — if empty, Hangfire worker is not running. Restart API.
3. Check `SyncScheduler.ScheduleAllActiveAccounts()` was called at startup (logged at startup).
4. Re-register recurring jobs: restart the API (scheduler runs on startup).
5. Recurring jobs register in the background once the API is listening, so a held Hangfire lock no longer delays or crashes startup. A process killed while holding `hangfire:lock:recurring-job:<id>` leaves the lock row until Hangfire.PostgreSql's `DistributedLockTimeout` (10 min default) passes; registration retries through that window. `Recurring job registration hit a Hangfire lock timeout (attempt n)` warnings and a `job-registration` readiness check still `Healthy` ("in progress") need no action. If the log shows `Recurring job registration gave up` and `/api/v1/health/ready` reports `job-registration` Unhealthy, the retry budget (storage lock timeout + 2 min) was spent: the API stays up with the jobs already in storage but this build's schedule changes are not applied — restart the API once the other lock holder is gone. Any other exception during registration stops the host, as it did when registration ran inline at startup.

## 5. (Retired)

The `bank_sync.audit_logs` table no longer exists (dropped by BankSync migration `M023_DropAuditLogs`); there is nothing to prune. The number is kept so the §7 and §8 references stay valid.

## 6. Data Retention Job Failing

**Symptoms:** `DataRetentionJob` ERROR in logs

**Steps:**
1. Check Hangfire Dashboard for job error details.
2. Common cause: DB connection issue. Fix DB, then re-trigger manually:
   ```csharp
   backgroundJobClient.Enqueue<DataRetentionJob>(j => j.RunAsync(false, CancellationToken.None));
   ```
3. Use dry-run mode first to verify: `j.RunAsync(true, ...)` — logs count without archiving.

## 7. Health Check Returning Unhealthy

```
GET /health/ready → 503
```

**Steps:**
1. Check response body: `{ "status": "Unhealthy", "checks": [ { "name": "database", "status": "Unhealthy" }, ... ] }` — each check is named. A check that fails with a plain message carries it as `description` (`migrations` naming the pending migrations; `hangfire` when its storage is reachable but no server is registered). A check that fails with an exception — `database`, or `hangfire` when its storage is unreachable — carries name and status only: the endpoint is unauthenticated, so the failure detail stays in the API log, not the response.
2. If `database` unhealthy: PostgreSQL is unreachable. Check Docker container status.
3. If still failing after DB restart: check connection string in `appsettings.json`.
4. If `migrations` unhealthy: the database was unreachable when the API started, so startup skipped module migrations and the API is serving a schema that is behind. The `description` lists the pending migrations per module (or just says the database is still unreachable — then step 2 applies first). Startup also skipped registering this build's Hangfire jobs (they write to the same database). Restart the API once the database is reachable; migrations then run as usual (§8 if one fails) and the jobs are registered. Until then, requests against the missing schema fail with ordinary database errors that never mention migrations — this check is where that cause is named.

## 8. Startup Migration Failure

**Symptoms:** `deploy.sh` fails with `STARTUP MIGRATION FAILURE`, or the api container crash-loops and `docker compose -f docker/docker-compose.prod.yml --env-file docker/.env --env-file docker/.env.deploy logs api | grep StartupMigrationException` matches.

**Meaning:** a module's EF Core migration failed against a reachable database (or the database connection was lost after earlier modules had migrated), and the API refused to start rather than serve a half-migrated schema.

**Steps:**
1. Find the `STARTUP MIGRATION FAILURE: <Context> could not apply migration <Migration>` log line — it names the module's `DbContext` and the migration; the attached `StartupMigrationException` inner exception is the underlying database error.
2. Fix the underlying migration issue (or restore database connectivity) and ship a new commit.
3. Migrations are idempotent: the next start resumes from the failed migration rather than re-running earlier ones.

## 9. Rollback, Missed Deploys and Host Image Pruning

**Rollback:** run the *Deploy to VPS* workflow (`workflow_dispatch`) with `sha` set to the full commit SHA to return to. It redeploys that commit's images under the current compose config. The commit must postdate deploy-by-SHA, and its images must still exist in ghcr (the weekly *Prune Images* workflow keeps the newest 30 versions per service).

**Missed deploy:** when a push to `main` started no workflow runs (the commit shows none under Actions), its images were never published and it was never deployed. Run the *Docker Build* workflow (`workflow_dispatch`) on `main`: a dispatch on `main` publishes the images of `main`'s head at that moment, as a push does; a dispatch on any other branch only builds and scans. Once that run has succeeded, run *Deploy to VPS* (`workflow_dispatch`) on `main` with `sha` empty. A dispatched build does not start a deploy by itself.

**Rollback past a migration that drops tables:** redeploying an earlier SHA runs code that still maps the dropped tables, so it fails on them and the tables stay gone. Undo in this order: (1) run each affected module's `Down` to the migration before the drop (`dotnet ef database update <previous migration> --context <Context>`), (2) restore the dropped tables' rows from the latest nightly backup (`pg_restore --data-only` of just those tables), (3) then redeploy the earlier SHA. Check each module's migration history before step 3 shows the earlier migration as the last applied. The migration's pull request names the tables it drops and the previous migration of each module, never their rows.

**Host pruning:** every deploy pulls one image per service per commit onto the host. The weekly *Prune Host Images* workflow (Mondays 07:00 UTC, self-hosted deploy runner, `docker/prune-host-images.sh`) keeps the newest **5** SHA-tagged images of each `ghcr.io/lifekit-hq/finance-sentry-*` repository and removes older ones. Five commits back stay on the host, so a rollback to a recent commit needs no pull; anything older is pulled from ghcr as usual. It never removes an image used by a container, never forces removal, and only touches those repositories' SHA tags (not `:local`, not other projects' images, not volumes).

- Dry run: dispatch *Prune Host Images* with `dry_run` ticked, or run `docker/prune-host-images.sh --dry-run` on the host. The job log lists every `removed` / `would remove` / `keep` decision.
- Change the retention: edit the `KEEP_NEWEST` constant in `docker/prune-host-images.sh`.

## 10. (Removed) Problem Reports

In-app problem reports and their forwarding job were removed. Its `companion.problem_reports` table was dropped (Companion M008).

## 11. Logto Unavailable (Break-glass Password Sign-in)

Normal sign-in is Logto only. The one password path left is `POST /api/v1/auth/login` for an account that **already has a password hash**; no screen offers it, nothing creates passwords any more, and with the flag off (the default) the route answers `404` as if it did not exist. Use it only while Logto cannot be restored in time:

1. Set `AUTH_PASSWORD_LOGIN_ENABLED=true` in `docker/.env.sops` (prod) or `docker/.env` (dev) and recreate the `api` container.
2. From the app's origin, in the browser console: `fetch('/api/v1/auth/login', {method: 'POST', headers: {'Content-Type': 'application/json'}, body: JSON.stringify({email: '<owner email>', password: '<password>'})})`. The response sets the session cookies; reload the app. Five failed attempts lock the account for five minutes.
3. When Logto is back, set the flag back to `false` (or remove it) and recreate the `api` container. Passwords already stored stay as they are; accounts created by invite have none and cannot use this path.

## 12. Account Closure and Purge

A person closes their own account from Settings (Danger zone). It is reversible for 30 days, then the `account-purge` Hangfire job (daily 03:30 UTC) erases it for good.

- **Who is closed, and when they purge:** `SELECT "UserId", "ClosedAt", "PurgeDueAt" FROM auth."AccountClosures" WHERE "ReopenedAt" IS NULL AND "PurgedAt" IS NULL;` - People in the app shows the same rows as `Closed` with their purge day.
- **Reopen** (before `PurgeDueAt`): an Owner presses Reopen on the person in Settings → People (`POST /api/v1/people/{userId}/reopen`). It lifts the lockout and stamps `ReopenedAt`; the person signs in through Logto again, which relinks their identity. Provider keys deleted at closure are gone: they reconnect each provider.
- **Purge did not run:** check `account-purge` in the Hangfire dashboard (§4). The job is idempotent - a failed run leaves the closure pending and the next run retries it; a purged closure (`PurgedAt` set) is never picked up again.
- **Audit:** a purged closure keeps its row (`PurgedAt`, `ErasedRows` per module, `CredentialRevocation`). Never delete these rows; they are the record that the erasure happened.
- Do not edit `PurgeDueAt` to hurry a purge in production: once it runs, nothing is recoverable short of a backup restore.

## 13. Fleet-agent Identity (Accept, Limit, Revoke)

The fleet's own service identity is the Logto machine-to-machine application `fleet-agent` (created by `scripts/identity/fleet-agent.sh` in lifekit-stack; the app never holds its secret). The API accepts its access tokens as a second bearer scheme next to the user session, on the fleet endpoints only:

| Scope | Endpoint | Does |
| --- | --- | --- |
| `fleet:read` | `GET /api/v1/fleet/transactions`, `GET /api/v1/fleet/categories`, `GET /api/v1/fleet/sync-streaks` | reads the Owner's transactions, the category list and the sync streaks (`scripts/harness/outcome_metrics.py --sync-streaks` records Done measure 1 from a saved answer) |
| `fleet:recategorise` | `PUT /api/v1/fleet/transactions/{id}/category` | files one transaction under another category; the response names the previous one, and PUTting it back undoes the change. Moves into or out of `INCOME`, `TRANSFER_IN`, `TRANSFER_OUT`, `LOAN_PAYMENTS`, `RENT_AND_UTILITIES` and `FAMILY_SUPPORT` (computed, never stored), and moves across the day-to-day spend set the coverage sentinel reads (`FOOD_AND_DRINK`, `TRANSPORTATION`, `GENERAL_MERCHANDISE`, `ENTERTAINMENT`, `PERSONAL_CARE`; a move inside the set is allowed), answer `409` (they change money figures, not a label). Each change is on the audit trail (`FleetAgent`, ids and the field name only). The Owner's own Change category on the Transactions detail is the same rule at `PUT /api/v1/accounts/transactions/{id}/category`, audited as `OwnerSession`; `changeGroup` on each category says where a row may move |

- **What a token must be:** issued by the `Auth:Oidc` authority (or `Auth:FleetAgent:Authority`), audience `https://fleet.lifekit.internal/api`, unexpired, signed with a key from the provider's discovery document, machine-to-machine (`sub` equals `client_id`; `Auth:FleetAgent:ClientId` pins the application when set) and carrying at least one fleet scope. A session token, a token of another application or audience, an expired one or one with no fleet scope gets `401`; a valid token without the scope the endpoint needs gets `403`.
- **Who it acts as:** the one Owner account (set `Auth:FleetAgent:ActAsUserId` when there are several). With zero or several Owners and no account named, or when that Owner is locked out, every fleet token gets `401`.
- **Not durable:** a recategorisation is not marked as a manual choice. A later operator recategorise pass (`RecategorizationCommand` → `TransactionRecategorizationService.ReResolveFromStoredSignal`) re-resolves rows from their stored signal and can silently revert the agent's or the Owner's change, with no audit entry. PUT the category again to redo it.
- **What it cannot do:** nothing outside the table. The scheme is never the default, so every other endpoint (money, accounts, connections, ownership, Research) still sees only the user scheme and answers a fleet token `401`; no scope exists for those writes.
- **Revoke:** `bash scripts/identity/fleet-agent.sh revoke` (lifekit-stack) takes the app's role away: Logto keeps issuing it tokens, but with no scope, and this API refuses those with `401`. A token already issued lives out its hour. After a leak run `rotate` first (the old secret stops at once), and `revoke --delete` to stop all tokens. To refuse the fleet on this side alone, set `AUTH_FLEET_AGENT_ENABLED=false` in `docker/.env.sops` and let the next deploy recreate the `api` container; nothing is restarted by hand.

## 14. Error Tracker Reports

The api, the MCP host, the gateway and the browser report errors to the shared tracker (lifekit-stack's Bugsink, `docs/runbook.md` "Error tracker and its door" there). Each service is its own tracker project: `finance-sentry-api`, `finance-sentry-mcp`, `finance-sentry-gateway` and `finance-sentry-web`.

- **What is sent.** Unhandled exceptions, and Serilog events at Error and above (after `ExpectedLevelSink` has lowered the expected ones, so a line that is logged below Error is not reported). A scheduled sync (a bank account, IBKR, IBKR Flex, Binance and Revolut X) logs a failed attempt at Warning when its failure classifier reads it as transient, rate limited or not ready, and at Error otherwise (`SyncFailureLogLevel`), so the line for a provider outage that the next run clears is not an issue; one that lasts is reported as a failing sync (section 1, step 8). A crypto run in which every user failed still ends Failed, and Hangfire's line for a failed run is an Error. An exception the api's `ApiExceptionHandler` caught is reported only through its log line: it logs what it answers with a 5xx at Error and a 4xx at Warning, so a 4xx such as the signed-out `GET /api/v1/auth/me` 401 is not reported. The SDK's middleware would report every caught exception whatever the status; `ErrorTracker` drops those reports (mechanism `IExceptionHandlerFeature`). The MCP host and the gateway register no exception handler. A caller that hangs up is not reported: the MCP host ends a request whose caller left (an `OperationCanceledException` or `IOException` once the request was aborted, the line ASP.NET Core's exception handler draws) as a 499, which the request log writes at Information, and writes an Error logged with that cancellation, such as JwtBearer's while a service token's check waits on the database, at Information (`CallerCancellation`). In the api, ASP.NET Core's exception handler answers such a request 499 itself. Information events travel as breadcrumbs. `SendDefaultPii` is off and nothing is traced. The release is the deployed commit (`IMAGE_TAG`) and the environment `production`. The services read the release and environment from `docker/docker-compose.prod.yml` (`Sentry__Release`, `Sentry__Environment`) and set neither themselves. The SDK starts as soon as the host is built, so a failure in migrations or a one-off command is reported too. Requests' headers, cookies, query string and body are dropped, and the SDK's HTTP handler is off so provider calls carry no tracking headers.
- **What is removed first.** `ErrorScrubber` (`backend/src/FinanceSentry.Infrastructure/ErrorReporting/`) runs as the SDK's `BeforeSend` and `BeforeBreadcrumb`: amounts, account and card numbers, IBANs, tokens and provider response bodies are replaced by `[removed]` in messages, exception values, extra data, tags and breadcrumbs, and the request's query string and body are dropped. It is pattern-based and errs toward removing, so a long number or a decimal is removed whether or not it was money. A new kind of value that a log line carries is a new pattern there, with a test. A provider's error body is the exception: no pattern can tell plain text or an HTML page apart from the rest of a message, so a provider client keeps the body out of its exception message and carries what it needs from it as typed fields (`TrueLayerException`'s consent flags, `BrokerAuthException.UpstreamBackendDown`, Enable Banking's error code).
- **The browser.** `@sentry/angular` started with `@lifekit-hq/core`'s reporter options and scrubbers (`provideDeferredErrorReporter`), beside the app's start and not in front of it, once `/error-reporter.json` arrives (an error before that is not reported). The frontend container writes that file at start from `FRONTEND_ERRORS_DSN` (`docker/error-reporter-entrypoint.sh`); it holds the DSN and environment only. The release is the commit baked into the bundle at build (`RELEASE` build argument, `frontend/src/app/core/build-info.ts`), so it always names the code that ran, even from a cached bundle. The DSN is the tracker's tailnet ingest, so a browser outside the tailnet reports nothing. The gateway adds the DSN's origin to the policy's `connect-src` (`Gateway:ErrorReporterDsn`).
- **A source that refuses the server.** An analyst-actions source that answers 403 Forbidden (MarketBeat's ratings page behind a bot challenge) is logged as blocked by the nightly `analyst-actions-ingestion` run: one Error, `Analyst source <source> is blocked`, on the second night in a row, when its sync-failure alert comes due, and a Warning on every other night, so a blocked stretch is one tracker event and never a stack trace a night. The streak lives in Hangfire's storage (hash `finance:jobfailure:analyst-source:<source>`), so an api restart does not reset it, and a night the source answers again resets it. No retry gets past a refusal: the source has to be replaced, or turned off with `AnalystSources__Marketbeat__Enabled=false`.
- **Turning it off.** A blank DSN turns a service's reporting off: `API_ERRORS_DSN`, `MCP_ERRORS_DSN`, `GATEWAY_ERRORS_DSN` and `FRONTEND_ERRORS_DSN` in `docker/.env.sops`. They are credentials that only authorize sending to their project. If one leaks, recreate the project in the tracker (lifekit-stack's `scripts/errors/add-project.sh`) and publish the new value.
- **Checking a service reports.** Each project's issue list in the tracker shows the events with the deployed commit as their release; an Error-level log line in a service is one issue, never one per occurrence. To send one deliberate error, run `report-test` in the deployed container, `docker exec finance-sentry-api dotnet FinanceSentry.API.dll report-test` (likewise `finance-sentry-mcp` with `FinanceSentry.Mcp.dll` and `finance-sentry-gateway` with `FinanceSentry.Gateway.dll`). It logs one Error with a fake amount and IBAN, flushes and exits without serving. The issue must show the deployed commit as release and `[removed]` for both. Resolve the issue afterwards. For the browser, errors thrown in the developer console are sandboxed and never captured: from the console add a button with `addEventListener('click', () => { throw new Error('Deliberate test error') })` (an inline `onclick` is blocked by the page's policy), append it to the page and click it, then look for the issue in `finance-sentry-web`.

## 15. Pages Answer 400 "Request Header Or Cookie Too Large"

Browsers send a host name's cookies to every port on it, so the app's requests carry the cookies of every other app served on another port of the same Tailscale host name. The gateway drops the `Cookie` header on its frontend routes, because nginx rejects a header line over 8 KB with this 400 and the static frontend reads no cookie; the `/api/**` routes still forward it.

- **Reproduce:** `curl -s -o /dev/null -w '%{http_code}\n' -H "Cookie: x=$(head -c 9000 /dev/zero | tr '\0' x)" http://127.0.0.1:8080/dashboard` on the host. 200 is right; 400 means a frontend route forwards cookies again.
- **A 431 from the gateway itself** means the browser's cookies for the host name passed Kestrel's 32 KB header limit, which every route shares. Find the app that writes the large cookies; until it is fixed, clearing that site's cookies in the browser brings the app back, and signs the browser out of every app on that host name.

## Contact

- On-call channel: `#finance-sentry-oncall`
- Escalation: DBA team for database issues; TrueLayer / Monobank support for provider API issues.
