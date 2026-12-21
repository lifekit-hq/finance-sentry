# Finance Sentry — Agent Harness

## What this is

An ASP.NET Core 10 modular monolith with an Angular 22 SPA that turns one owner's bank, broker and crypto feeds into one trusted picture of his money. Spec-driven via speckit.
[`VISION.md`](VISION.md) is the acceptance policy: check each change against its Accepts, Resists and Success sections before starting.

## Commands

```bash
# One local check, the same steps as the pull request CI (Docker, Playwright and the live smoke run only in CI)
scripts/check.sh

# Restore + build (required on a fresh clone or after switching branches)
cd backend && dotnet restore FinanceSentry.sln --locked-mode
dotnet build FinanceSentry.sln --no-restore -c Release

# Tests: no filter, no -m flags (`backend/Directory.Build.rsp` pins one build node).
# `scripts/test-backend.sh` runs each test project one at a time in a 2 GB SDK container
# (docker/docker-compose.test.yml), the production host's per-build limit.
dotnet test FinanceSentry.sln --no-build -c Release

# Frontend (required when touching app-surface UI).
# @lifekit-hq/* installs from GitHub Packages: export NODE_AUTH_TOKEN=$(gh auth token)
# (token needs read:packages; see frontend/.npmrc).
cd frontend && npm ci && npm run lint && npm run build && npx playwright test

# Harness hooks (`.claude/hooks/`, plain Python): each hook is proven in both directions.
tests/harness/run.sh
```

PreToolUse blocks `Edit`/`Write` on `Migrations/`, lint and format configs and screen baselines; PostToolUse runs `eslint --fix` or `dotnet format` on the touched file. Decisions log to the gitignored `.claude/hooks.log.jsonl`.

- **Gate.** Every change reaches `main` through a pull request. The crew's review and the required checks on `main` gate it; the merge review is the last step. The org standard [REPO-STANDARD.md](https://github.com/lifekit-hq/.github/blob/main/REPO-STANDARD.md) and the constitution's Code Review section say what each check and review covers.
- **Local gate.** A hand push runs through no-mistakes first. [`.no-mistakes.yaml`](.no-mistakes.yaml) pins its lint and test steps; [the gate contract](docs/harness/gate-contract.md) freezes its version and models.

## Where truth lives

- Architecture principles, testing requirements, quality gates and branching: [constitution](.specify/memory/constitution.md). It wins.
- Scope: until Done, polish BankSync, BrokerageSync, CryptoSync, Wealth, Auth and Core. Fixes only in Research, Radar, Companion, Agent, Mcp, Events, Alerts, Subscriptions, Budgets, Risk, Retention and PortfolioConstruction. [VISION.md](VISION.md) decides new work and what Done means.
- Architecture tests: `backend/tests/FinanceSentry.Tests.Unit/Architecture/` enforce module boundaries, ports and migration discovery; they run in the backend suite.
- Deploy: a push to `main` builds images (Docker Build), then Deploy to VPS deploys that commit's SHA on the self-hosted runner. Rollback: the Deploy workflow's `sha` input.
- Money math: [money semantics](docs/money-semantics.md) and [finance framework](docs/finance-framework.md), changed in the same diff as the code.
- Stack, layout, conventions, CQRS, migrations ordering, auth, encryption: [app state](docs/claude/app-state.md). Test creds and golden paths: [QA guide](docs/claude/qa.md). Agent pipeline: [AI pipeline](docs/claude/ai-pipeline.md).
- Operations: [reference runbook](docs/OPERATIONS_RUNBOOK.md). Roadmap: [specs/ROADMAP.md](specs/ROADMAP.md). Domain words: [CONTEXT.md](CONTEXT.md).
- Memory: durable project facts live in the vault, `~/memory/projects/finance-sentry/` (`plan.md`, `STATUS.md` while parked, `log.md`). Auto-memory is disabled by policy (`CLAUDE_CODE_DISABLE_AUTO_MEMORY=1`).

## Held paths

A merge that touches these waits for the owner's click:

- `.sops.yaml`, `docker/.env.sops`: secrets.
- `backend/src/FinanceSentry.Modules.Auth/`: sign-in.
- `backend/**/Migrations/**`: a migration can be destructive; the guard hook also blocks agent edits here.
- Money, sync and sign-in changes: a fix is checked on the reported data. Before the change, its proof reproduces the reported failure on that data; after it, the proof passes. The owner approves the before and after of the figure or screen, not the code. Those figures are the owner's, so the proof is shared with the owner privately, never in the public pull request.

## Smoke journeys

The post-deploy live smoke in [`deploy.yml`](.github/workflows/deploy.yml) runs [`frontend/e2e/live/smoke.spec.ts`](frontend/e2e/live/smoke.spec.ts) against the stack just deployed. It is read-only and stays under five minutes:

1. The API health endpoint responds ok through the gateway.
2. Sign-in through Logto as the smoke user lands on a populated dashboard.
3. The transaction ledger renders with live data.

## Gotchas

- `dotnet build --no-restore` fails on a fresh clone: always restore first.
- Backend restore is locked: every project has a `packages.lock.json`. After changing a package reference, run `dotnet restore` and commit the lock files it writes.
- Never change `Host=postgres` to `localhost`, or edit connection strings or env config, to work around Docker. Fix the root cause.
- The commit hook (`.husky/pre-commit`, lint-staged on staged frontend files) assumes `frontend/node_modules` exists. Do not bypass it.
- Harness budget: new harness work is taken only when it serves a Done item or a finding class seen in two or more runs. Otherwise it waits.
- Only `README.md`, `AGENTS.md`, `CLAUDE.md`, `VISION.md` and `CONTEXT.md` at the repository root, plus `CHANGELOG.md` where releases are cut.
- A bare `.dockerignore` pattern matches only at the context root in this BuildKit version: nested outputs are `**/<name>` (`**/bin`, `**/obj`, `**/node_modules`). A miss shows up as a stray `obj/` over a fresh restore (NETSDK1064) or the runner's `frontend/node_modules` entering the image.
- `docker/Dockerfile`, `Dockerfile.mcp` and `Dockerfile.gateway` set `NUGET_PACKAGES=/src/.nuget/packages` and restore into the build layer, not a `--mount=type=cache` mount: BuildKit GC dropped packages between restore and publish.
- `dotnet tool restore` needs its manifest at the repo root `.config/dotnet-tools.json`, not under `backend/`.
- The frontend `initial` bundle budget in `frontend/angular.json` is a ratchet: raise it deliberately, never to silence a warning. Changes to `docker/nginx.frontend.conf` or `Dockerfile.frontend.prod` trigger the Frontend CI LCP gate.
- A PR title carries the highest-ranked commit type (`feat` > `fix` > `perf`/`refactor` > `docs` > `chore`): squash makes it main's only message. Release PR and version bumps go through the release bot app token, never by hand.
- A contract-test `*Shape` record that gains a field needs the matching `*Result` field, or JSON deserializes the missing key to null silently; the test fails on a null assertion, not a compile error.
- Migrations run module by module, not by timestamp: a cross-schema migration needs the split `Migrate(target)` pattern (details in app state).
