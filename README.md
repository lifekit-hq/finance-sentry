# Finance Sentry

[![Release](https://img.shields.io/github/v/release/lifekit-hq/finance-sentry?sort=semver)](https://github.com/lifekit-hq/finance-sentry/releases)
[![Backend CI](https://github.com/lifekit-hq/finance-sentry/actions/workflows/backend-ci.yml/badge.svg)](https://github.com/lifekit-hq/finance-sentry/actions/workflows/backend-ci.yml)
[![Frontend CI](https://github.com/lifekit-hq/finance-sentry/actions/workflows/frontend-ci.yml/badge.svg)](https://github.com/lifekit-hq/finance-sentry/actions/workflows/frontend-ci.yml)
[![Deploy](https://github.com/lifekit-hq/finance-sentry/actions/workflows/deploy.yml/badge.svg)](https://github.com/lifekit-hq/finance-sentry/actions/workflows/deploy.yml)

Personal finance aggregation platform — bank accounts, crypto, brokerage, budgets, subscriptions, and alerts in one place.

## Features

Each capability carries its tier. **Production** means the owner uses it on live accounts. **Experimental** means it is built and works, but has little use yet; it takes fixes only until Done (see [VISION.md](VISION.md)). **Paper** means specified but not built.

- **Bank sync** (production) — TrueLayer (EU/UK open banking) and Monobank; cursor-based incremental transaction sync
- **Crypto and brokerage sync** (production) — Binance, Revolut X, Interactive Brokers and Inzhur (read-only cabinet sync)
- **Home and book vs S&P 500** (production) — multi-currency net worth, money flow and category breakdown; the book against the S&P 500 over 12 months. The since-inception row is not yet live.
- **Ledger tools over MCP** (production) — the advisor agent reads balances, transactions, positions, sync health and research through curated tools
- **Credential encryption** (production) — AES-256-GCM for all stored credentials
- **Subscription detection** (experimental) — a merchant and cadence heuristic over synced transactions, installment-aware for Monobank
- **Budget tracking** (experimental) — spending per category, with budgets estimated from past months
- **Alerts** (experimental) — unusual spend detection and configurable thresholds

## Non-goals

finance-sentry does not:

- place trades, hold a broker write credential, or rebalance a portfolio; the owner executes every trade by hand
- give financial, investment, tax or legal advice
- copy a broker's or exchange's own screens, or ask the owner to fill in budgets by hand
- pay for data; its feeds come from free sources

## Not financial advice, no warranty

Finance Sentry is a personal tool that shows you information about your own money: balances, totals, scores, verdict
words (StrongBuy, Buy, Wait, Avoid, or NotScored; see the glossary in [CONTEXT.md](CONTEXT.md)) and AI-written text. None of it is financial, investment, tax or legal advice, and none of it
is a recommendation to buy, sell or hold anything. The app never places a trade. The software is provided as it is,
without warranty of any kind, under its licence; the data comes from third parties and can be late, wrong or missing.
Check anything that matters against the source.

If you run your own copy you are the operator of that instance. You are responsible for who you invite, for what you
tell them, and for complying with the laws that apply to you. The privacy notice (`/privacy`) and terms (`/terms`)
shipped in the app are templates written for the original owner's instance: they have had no legal review, so replace
the bracketed details and have them reviewed before you rely on them. The Ledger's verdicts and recommendations are
owner-only (they need the `ai.use` permission), and every place that shows one is labelled informational and not
advice.

Every person can download their own data (Settings → Your data, `GET /api/v1/account/export`): one JSON file of their
own rows, with no stored secrets. Its format is in [`docs/DATA_EXPORT_GUIDE.md`](docs/DATA_EXPORT_GUIDE.md).

## Prerequisites

- Docker & Docker Compose

## Local Development

All `docker compose` commands assume `cd docker` first.

### Service map

| Service | Container | Port |
|---|---|---|
| Frontend (Angular dev server) | `finance-sentry-frontend` | 4200 |
| Backend API (.NET 10) | `finance-sentry-api` | 5001 (host) → 5000 (container) |
| PostgreSQL 14 | `finance-sentry-postgres` | 5432 |

Startup order enforced by health checks: `postgres → api → frontend`.

| URL | What |
|---|---|
| http://localhost:4200 | Angular SPA |
| http://localhost:5001/api/v1 | REST API |
| http://localhost:5001/api/v1/health | Liveness probe |
| http://localhost:5001/api/v1/health/ready | Readiness probe (per-dependency: `database`, `hangfire`) |
| http://localhost:5001/metrics | Prometheus exposition (scrape-only) |
| http://localhost:5001/swagger | Swagger UI |
| http://localhost:5001/hangfire | Hangfire dashboard |
| http://localhost:3000 | Grafana (dashboards) — **dev compose only**; on the VPS it lives in lifekit-stack |
| http://localhost:9090 | Prometheus — dev compose only (same) |

### Run everything

```bash
docker compose -f docker-compose.dev.yml up -d --build       # first time / after backend changes
docker compose -f docker-compose.dev.yml up -d               # subsequent runs
```

### Run services separately

```bash
docker compose -f docker-compose.dev.yml up -d postgres api  # db + api only
```

For native frontend with hot reload:

```bash
docker compose -f docker-compose.dev.yml up -d postgres api
cd ../frontend && npm start
```

### Rebuild

```bash
docker compose -f docker-compose.dev.yml up -d --build api         # rebuild and restart api
docker compose -f docker-compose.dev.yml build --no-cache frontend  # clean frontend rebuild
```

Backend (`.cs`) edits require an api rebuild. Frontend (`.ts`/`.html`) edits hot-reload via the bind mount.

### Logs / shell

```bash
docker compose -f docker-compose.dev.yml logs -f api
docker compose -f docker-compose.dev.yml ps

docker exec -it finance-sentry-api sh
docker exec -it finance-sentry-postgres psql -U finance_user -d finance_sentry
```

### Stop / clean

```bash
docker compose -f docker-compose.dev.yml down                 # stop + remove containers
docker compose -f docker-compose.dev.yml down -v              # also drop postgres volume (wipes DB)
```

### Environment variables

| Variable | Description |
|---|---|
| `ConnectionStrings__Default` | PostgreSQL DSN |
| `Deduplication__MasterKeyBase64` | AES-256 master key (base64, 32 bytes) |
| `Jwt__Secret` | JWT signing secret (≥32 chars) |

## Observability (feature 023)

The **dev** compose stack runs **Prometheus + Grafana** alongside the app so failures announce
themselves instead of being found days later via `ssh`+`grep`.

On the VPS that trio moved out of this repo on 2026-09-06
([lifekit-stack#133](https://github.com/lifekit-hq/lifekit-stack/pull/133)): it was box infrastructure
living in one product's compose file, on this product's private network, which is why Prometheus could
only ever see one target and nothing else on the box had alerting at all. It now scrapes devclaw too and
carries the box's alert rules. What stays this repo's job is unchanged — the `/metrics` endpoint, the
dashboards below.

- **Metrics** — the API is instrumented with OpenTelemetry and exposes Prometheus exposition at `/metrics`
  (ASP.NET Core request rate/latency/errors, .NET runtime, and custom `finance_jobs_*` per-job counters).
  Prometheus scrapes it every 15s; retention ~30d, hard-capped at 5GB.
- **Logs** — every .NET host (api, gateway, mcp) writes one compact JSON object per stdout line with
  the W3C trace and span ids as `@tr`/`@sp` (platform contract, spec 048). No host writes a Loki or file
  sink of its own: the box otel-collector's `filelog/docker` pipeline reads container stdout into Loki
  (`service_name="docker"`; `app`/`module` live in the JSON body, so queries `| json`). Dev compose has no
  collector — read logs with `docker compose logs`. EF Core SQL is suppressed to `Warning` by default (raise via
  `Serilog:MinimumLevel:Override` in config). An unhandled exception that kills the api process is logged
  at `Fatal` and the console is flushed before exit (`FatalErrorHook`).
- **Traces** — a gateway → api → Npgsql trace spine: gateway and API export OpenTelemetry traces over
  OTLP/HTTP to `Observability__Otlp__Endpoint` (default `http://otel-collector:4318`; empty disables the
  exporter, which is how the dev compose runs — there is no collector in dev). API log lines carry
  the W3C trace and span ids (`@tr`/`@sp` in the JSON body, on stdout and in Loki), so a Tempo trace and its Loki lines join on the same id; the Grafana logs dashboard
  filters by that trace id. Hangfire jobs carry the context across the queue (`HangfireTracingFilter`,
  source `FinanceSentry.Hangfire`): an ad-hoc enqueue runs as a child span of the enqueuing request, while
  a recurring run — and every automatic retry, which may fire hours after the request closed — starts
  its own trace and links to the originating context instead (`hangfire.job_id` / `hangfire.retry_count`
  tags group the attempts of one job). The retry rule keys on Hangfire's automatic `RetryCount` only:
  a manual dashboard Requeue re-performs under the stored `traceparent` and appears as a child span on
  the original request trace however much later it runs (a job with `Attempts = 0` never has a
  `RetryCount`, so its requeue is parented; one whose retries were exhausted keeps it, so its requeue is
  linked) — a known gap tracked as its own follow-up. `/metrics` scrapes
  and parentless Npgsql spans (polling outside any request or job) are not traced.
- **Dashboards** — provisioned as code under `docker/observability/grafana/provisioning/`, one home for
  both Grafanas: the dev compose mounts the directory, and `deploy.sh` publishes the same JSON to the
  host directory lifekit-stack's Grafana provisions from. The main dashboard ("Health at a glance")
  answers *is it healthy now, did last night's jobs run?* at a glance; the availability panel turns red
  within ~60s of an API outage.
- **Jobs** — Hangfire storage moved to PostgreSQL (`hangfire` schema) so job history/schedule survive
  restarts. The Hangfire dashboard at `/hangfire` is served, in every environment, only to a signed-in
  account holding the `Owner` role (access path: [runbook §4](docs/OPERATIONS_RUNBOOK.md)).

```bash
# bring the stack up (adds prometheus, grafana)
cd docker && docker compose -f docker-compose.dev.yml up -d --build

curl -s http://localhost:5001/metrics | grep finance_jobs_        # custom job metrics present
curl -s http://localhost:5001/api/v1/health/ready                 # {"status":"Healthy","checks":[...]}
# open http://localhost:3000 (admin/admin by default) → Finance Sentry → Health at a glance
```

**Production notes** — Grafana + Hangfire dashboards are reachable only over Tailscale serve (not the
public funnel), and Hangfire additionally requires the owner's sign-in; `/metrics` is scrape-only.
`GRAFANA_ADMIN_USER` / `GRAFANA_ADMIN_PASSWORD` / `GRAFANA_ROOT_URL` now belong to **lifekit-stack's** env file, not this repo's `.env.sops`;
`Observability__Otlp__Endpoint` stays here; api and gateway both join `lifekit-shared` to reach lifekit-stack's OTLP collector. Alert rules are no longer deferred
and no longer this repo's: they are provisioned files in lifekit-stack, including job silent-failure alerting
(`finance-job-consecutive-failures`, on the app's `finance_job_consecutive_failures{job}` gauge).

## Running Tests

```bash
# Backend unit + integration tests
cd backend && dotnet test

# Frontend unit tests (Vitest)
cd frontend && npm test              # headless Chromium by default
cd frontend && npm test -- --no-headless   # visible browser, for debugging
```

## Architecture

```
frontend/                             Angular 22 SPA — strict TypeScript, standalone components
                                      NgRx SignalStore, lazy-loaded feature modules
backend/
  src/
    FinanceSentry.API/                ASP.NET Core 9 host — middleware, DI, migration runner
    FinanceSentry.Core/               Shared interfaces and domain primitives
    FinanceSentry.Infrastructure/     Cross-cutting: encryption, logging
    FinanceSentry.Modules.Auth/       Invite or Logto-role onboarding (People), login and org OIDC (Logto) sign-in, JWT + refresh tokens
    FinanceSentry.Modules.BankSync/   Monobank + TrueLayer sync, transactions, dashboard
    FinanceSentry.Modules.CryptoSync/ Binance + Revolut X integrations, crypto holdings
    FinanceSentry.Modules.BrokerageSync/ IBKR (Flex statements + optional live feed), Inzhur (daily cabinet read), brokerage holdings
    FinanceSentry.Modules.Budgets/    Budget definitions, spend tracking per category
    FinanceSentry.Modules.Alerts/     Alert rules, unusual spend detection, nightly job
    FinanceSentry.Modules.Subscriptions/ Recurring charge detection (heuristic, installment-aware)
docker/
  docker-compose.dev.yml             Full stack (postgres + api + frontend)
  Dockerfile                         Multi-stage backend build with BuildKit cache mounts
  Dockerfile.frontend                Node 22 Alpine, ng serve
```

Each module follows the same internal structure: `Domain/` → `Application/` (CQRS via MediatR) → `Infrastructure/` (EF Core, external clients, Hangfire jobs) → `API/` (controllers). Modules register themselves via `IModuleRegistrar` (every host: API and MCP), `IWorkerRegistrar` (API host only: hosted services, key rotation, the credential key) and `IJobRegistrar` (API host only: Hangfire schedules) — no manual wiring in `Program.cs`.

## Versioning & Releases

Finance Sentry ships as a single product with one [SemVer](https://semver.org/) version (`vX.Y.Z`), managed by [release-please](https://github.com/googleapis/release-please):

- Every change lands on `main` as a small, self-contained [Conventional Commit](https://www.conventionalcommits.org/) (`feat:` → minor bump, `fix:` → patch, `feat!:` → major).
- Each push to `main` is deployed to production automatically (`deploy.yml`) once Docker Build has published that commit's images; the deploy pulls them by commit SHA, and a manual `workflow_dispatch` with a `sha` input redeploys an older commit (rollback).
- release-please maintains an open **release PR** that accumulates commits into a draft [CHANGELOG](CHANGELOG.md) entry. Merging it cuts the release: tag `vX.Y.Z`, GitHub Release with notes, and version bumps in `version.txt`, `frontend/package.json`, and `FinanceSentry.API.csproj` — all in one automated commit.
- Deploys are continuous; releases are milestones. Cut one whenever a meaningful increment is complete (typically after each feature spec lands).

The current version lives in [`version.txt`](version.txt). Release history: [GitHub Releases](https://github.com/lifekit-hq/finance-sentry/releases) · [CHANGELOG.md](CHANGELOG.md).

## Development Workflow

This project uses **speckit** — a spec-driven development toolchain built on top of Claude Code.

```
constitution → spec → plan → tasks → implement
```

| Command | Purpose |
|---|---|
| `/speckit.specify` | Create or update a feature spec |
| `/speckit.plan` | Generate implementation design from the spec |
| `/speckit.tasks` | Generate ordered task list from the plan |
| `/speckit.implement` | Execute tasks from `tasks.md` |
| `/speckit.analyze` | Cross-artifact consistency check |

Specs live in `.specify/specs/<feature>/`. Architecture principles and quality gates are in [`.specify/memory/constitution.md`](.specify/memory/constitution.md).

## MCP Server

Finance Sentry ships a **Model Context Protocol (MCP) server** (`FinanceSentry.Mcp`) that lets MCP-capable clients — Claude Desktop, Claude Code, or any MCP host — query live financial data without going through the REST API: balances, transactions, budgets, portfolio, risk, research and sync health. Every tool acts only for the signed-in person. It speaks `stdio` (a local client spawns it) or streamable HTTP (`MCP_TRANSPORT=http`, port `MCP_HTTP_PORT`, default 5100; production runs this for the OpenClaw agent).

### Connect Claude Desktop to a deployed instance

The tools read the database directly, so the stdio process runs on the box that hosts the stack. [`scripts/mcp-stdio.sh`](scripts/mcp-stdio.sh) starts a throwaway stdio container from the deployed `finance-sentry-mcp` image, on its compose network and with its environment, and keeps the MCP sign-in on the host so it survives redeploys. Copy it onto the box (needs `docker` and `jq`), then:

1. **Sign in once.** On the box run `mcp-stdio.sh login`. It prints a connect URL with a `127.0.0.1:<port>` callback; from the machine with the browser forward that port (`ssh -N -L <port>:127.0.0.1:<port> <box>`), open the URL and approve.
2. **Point Claude Desktop at it** in `claude_desktop_config.json`:

```json
{
  "mcpServers": {
    "finance-sentry": {
      "command": "ssh",
      "args": ["-T", "-o", "BatchMode=yes", "<box>", "/path/to/mcp-stdio.sh"]
    }
  }
}
```

On Windows with SSH set up inside WSL, use `"command": "wsl.exe"` with `"args": ["bash", "-c", "ssh -T -o BatchMode=yes <box> /path/to/mcp-stdio.sh"]`. `mcp-stdio.sh status` shows who is signed in; `logout` revokes it.

### Local development (stdio)

With the dev stack up (`docker compose -f docker/docker-compose.dev.yml up -d postgres api frontend`), sign in once with `dotnet run --project backend/src/FinanceSentry.Mcp -- auth login` (credentials land in `~/.config/finance-sentry/mcp-auth.json`), then point the client at `dotnet run --project /absolute/path/to/finance-sentry/backend/src/FinanceSentry.Mcp` with `MCP_TRANSPORT=stdio` and `ConnectionStrings__Default` set to the dev database. `backend/src/FinanceSentry.Mcp/mcp-probe.sh` drives a session from the shell.

See [docs/mcp.md](docs/mcp.md) for transports, identity and the tool catalogue.

## License & Security

MIT — see [LICENSE](LICENSE). Third-party notices: [backend/THIRD-PARTY-NOTICES.txt](backend/THIRD-PARTY-NOTICES.txt). To report a vulnerability, see [.github/SECURITY.md](.github/SECURITY.md).
