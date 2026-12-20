# Runbook: failure modes

Each failure mode gives its symptom, one check that tells it apart from its neighbours, and one action. Numbers match the sections of the [reference runbook](OPERATIONS_RUNBOOK.md), which holds the full detail, error codes and commands.

## 1. A bank or broker account stops syncing

- **Symptom:** the account shows `failed` or `reauth_required`; no new transactions.
- **Check:** the `error_code` on its latest `sync_jobs` row.
- **Action:** for a throttling or outage code (`MONOBANK_RATE_LIMITED`, `MONOBANK_UNAVAILABLE`, `TRUELAYER_UNAVAILABLE`), wait for the next scheduled cycle; for `ITEM_LOGIN_REQUIRED`, the owner re-links the account.

## 2. High error rate (5xx)

- **Symptom:** the error-rate alert fires; ERROR-level logs.
- **Check:** whether the errors name the database pool or a provider's API.
- **Action:** for pool exhaustion, raise `Max Pool Size` in the connection string; for a provider outage, wait, since its syncs fail until it recovers.

## 3. Slow queries

- **Symptom:** `SLOW QUERY` warnings above 100 ms.
- **Check:** `EXPLAIN ANALYZE` on the logged statement; look for a sequential scan or repeated round-trips.
- **Action:** add the missing index, or replace the loop with `Include()` or a join.

## 4. Recurring jobs not running

- **Symptom:** a job is missing from the Hangfire dashboard (`/hangfire`).
- **Check:** whether the dashboard lists a server.
- **Action:** if no server is listed, restart the API; it re-registers its recurring jobs at startup.

## 5. Retired

The `bank_sync.audit_logs` table no longer exists. The number is kept so the other references stay valid.

## 6. Data retention job failing

- **Symptom:** `DataRetentionJob` ERROR in the logs.
- **Check:** the job's error in the Hangfire dashboard; a database connection error is the usual cause.
- **Action:** fix the database, then enqueue the job again, dry-run first.

## 7. Health check returns unhealthy

- **Symptom:** `GET /health/ready` returns 503.
- **Check:** the named check in the response: `database` or `migrations`.
- **Action:** for `database`, restore PostgreSQL and recheck the connection string; for `migrations`, restart the API once the database is reachable.

## 8. Startup migration failure

- **Symptom:** the deploy fails with `STARTUP MIGRATION FAILURE`, or the API container crash-loops.
- **Check:** the log line `STARTUP MIGRATION FAILURE: <Context> could not apply migration <Migration>`; its inner exception is the database error.
- **Action:** fix the migration or the connectivity, then ship a new commit; migrations resume from the failed one.

## 9. Bad release or host disk full

- **Symptom:** the new version misbehaves after a deploy, or the host runs out of disk.
- **Check:** whether the commit you need is still among the newest five SHA-tagged images on the host.
- **Action:** run the Deploy workflow with `sha` set to the last good commit; for disk, run the Prune Host Images workflow.

## 10. Problem reports stay pending

- **Symptom:** reports sit in `Pending` and never reach the fleet inbox.
- **Check:** whether the log shows warnings (`not forwarded`) or nothing at all.
- **Action:** with no log lines, provision the relay key directory and redeploy; with warnings, fix the cause in `LastError`, then reset the row to `Pending`.

## 11. Logto unavailable

- **Symptom:** sign-in fails for everyone.
- **Check:** whether Logto itself answers; it is the only normal sign-in path.
- **Action:** restore Logto. Only while it cannot be restored in time, enable the break-glass password sign-in for an account that already has a password, and switch it off again afterwards.

## 12. Account purge did not run

- **Symptom:** a closed account is past its purge day but still present.
- **Check:** the `account-purge` job in the Hangfire dashboard.
- **Action:** let the next daily run retry it. Never edit `PurgeDueAt` to hurry a purge.

## 13. Fleet agent cannot read or change transactions

- **Symptom:** the fleet agent's calls answer `401` or `403`.
- **Check:** the token's scope and audience: `401` means the token is wrong or unscoped, `403` means the scope is missing for the endpoint.
- **Action:** for a leaked credential, rotate it; to stop the agent entirely, revoke its role in lifekit-stack.
