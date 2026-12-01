# How work is planned, built and shipped in finance-sentry

Read this first, then `AGENTS.md` (exact commands, gotchas; `CLAUDE.md` just imports it)
and `docs/claude/app-state.md` (layout, conventions, current state). The constitution at `.specify/memory/constitution.md`
wins over both on architecture, testing and code-quality gates.

## Planning

The project uses **speckit** (`.specify/`), driven from Claude Code skills:
constitution → `/speckit.specify` → `/speckit.clarify` → `/speckit.plan` →
`/speckit.tasks` → `/speckit.implement`. Artifacts land in
`specs/<nnn>-<slug>/` (`spec.md`, `plan.md`, `tasks.md`, `research.md`,
`data-model.md`, `quickstart.md`).

Not every change earns a spec. A bug fix or a single-PR increment plans in the
**PR description** — one reviewable increment per session. Reach for speckit only
when the ticket is a feature with more than one PR in it; `specs/ROADMAP.md`
holds the destination and the unimplemented specs.

Load-bearing decisions (a schema, an API shape, a money rule) go where the
feature's artifacts live: the `specs/<nnn>-…/` page for a spec'd feature, the PR
body otherwise. Money math additionally updates `docs/money-semantics.md` **in
the same diff** — that file is the source of truth for every money calculation.

## Build / test / verify

`.devclaw/verify` runs `tests/harness/run.sh` (Frontend CI's `Harness hook tests`
step — hooks, attribution script, scorecard page; plain Python plus `node`, seconds)
and then what Backend CI runs: restore → `dotnet build` (Release) → `dotnet test`
over the **whole solution, unfiltered**. Build parallelism is one
node (`backend/Directory.Build.rsp`), so no flags are needed; the default parallel run gets OOM-killed
inside the sandbox.

Not covered by that script, run by hand when the change touches them:

- **Frontend CI** — the rest of the `frontend-checks` job: `npm ci && npm run lint
  && npm run format:check && npm run drift && npm run build && npm run test:ci
  && npx playwright test` in `frontend/`. Needs
  `NODE_AUTH_TOKEN` (read:packages) for `@lifekit-hq/*` — see `frontend/.npmrc`.
- **Postgres-backed tests** — CI provides a `postgres:14-alpine` service; locally
  they skip (`[DockerRequiredFact]`, or a connection failure). A skip is not a pass:
  a change to EF mappings or migrations is only proven by the Postgres-backed test,
  so say so in the PR when you could not run it.
- **Coverage ratchet** — backend floor 25% line, enforced in CI only. Frontend
  floors live in `angular.json` (test → `ci`).

Gates that are not yours to edit: `.github/workflows/**`, `AGENTS.md`,
`.husky/**`, `frontend/.npmrc`, `global.json`, `Directory.Build.props`,
`Directory.Packages.props` — unless the ticket names them.

## Conventions

- **Branch**: `<type>/<issue#>-<slug>`, created with `gh issue develop <n> -b`.
- **Commit / PR title**: conventional commits, scope = module or spec number. A
  squashed PR's title must carry the *highest-ranked* type among its commits
  (`feat` > `fix` > `perf`/`refactor` > `docs` > `chore`) — the title becomes
  main's only commit message and release-please parses it.
- **PR body**: what + why, then a **Validation** section naming exactly what was
  run and its result (`.github/PULL_REQUEST_TEMPLATE.md` scaffolds it).
- Main is protected; everything lands via squash-merge PR with CI green.
- Releases are release-please's job — never hand-bump a version or tag. The
  pre-commit hook deliberately does **not** gate on a version bump; it runs
  lint-staged only, and the full lint and format check run in CI.
- Infrastructure changes (container, cron, workflow, external service, secret)
  need a companion PR to `lifekit-dashboard/backend/infra.json`.
- No new markdown files at the repo root — only `README.md` and `CLAUDE.md`.

## Learned constraints

CONSTRAINT: `.devclaw/verify`'s test phase boots the API host, which logs an `Error` line per
DbContext it cannot reach, so grepping its output for `error` says nothing — read the run's result off
xUnit's own lines (`^  Failed `, `Total tests:`, `Test Run Failed.`) instead.

## Traps

Durable repo gotchas live in `.devclaw/memory/`, indexed in `.devclaw/MEMORY.md`.
Read a fact when its hook bears on your task; add one (never a reworded sibling)
when you learn something a future session on a different task would need.
`.devclaw/trends.md` is written by devclaw's trend detector — observations, not
instructions.

## Learned constraints

CONSTRAINT: `.devclaw/verify`'s Release build of `FinanceSentry.Tests.Integration` is OOM-killed in the
devclaw worktree sandbox under the SDK's default server GC (`csc` exit 137 as MSB6006) whenever the host
is loaded and swap is full — `-m:1` alone is not enough. Re-run it as
`DOTNET_gcServer=0 DOTNET_GCConserveMemory=9 .devclaw/verify --skip-restore`; that project then compiles
in ~20 s. The env prefix stays out of the script, which the test pass froze.

CONSTRAINT: the devclaw sandbox's no-mistakes state (`/var/lib/devclaw/no-mistakes/state.sqlite`) holds a single
finance-sentry run, so an N-run attribution window for the harness scorecard cannot be produced here — it has to be
read on the machine that holds the history, and `scripts/harness/attribution.py` must be given `--archive-cycle`
there so the reading lands in the page's cycle history. A reading pasted into an issue comment is not a record:
cycle 1 arrived truncated and lost its review rounds and recurrence. The script now warns when `--embed-into` runs
without `--archive-cycle` (`tests/harness/test_attribution_archive_guard.py`).

CONSTRAINT: a test that fails only inside the full-solution run and passes alone is not automatically host flake.
`SshProblemReportRelayTests.A_hung_ssh_is_killed_at_the_timeout_and_fails` read that way and was a real
unbounded-latency bug: `Process.Kill(entireProcessTree: true)` walks the whole process table per tree node, which
costs seconds here (see `.devclaw/memory/pid1-never-reaps-so-zombies-linger.md`). Measure the suspect call before
blaming the host.
