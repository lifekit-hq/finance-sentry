<!-- SYNC IMPACT REPORT - Constitution 1.4.2
Version: 1.4.1 → 1.4.2
Bump Type: PATCH (truth pass, #1627: each claim checked against the code)
Changed (1.4.2): the stack minimums (.NET 10, Angular 22, LLM and monitoring as built); the
  Principle II gates per platform; Principle I (modules deploy together); Principle V (tokens are
  HttpOnly cookies, not held in memory by the SPA); Principle VI (@lifekit-hq/ui); the Testing
  coverage floor (a 25% ratchet, the 80% target not enforced); Versioning and Deployment (release-please
  owns versions, one tag; deploys are continuous on merge to main). The Qwen and Copilot toolchains
  were removed. Principle VI's ESLint list now names the repo's own rules.
Sections kept: Principles III, IV, VII; Code Review CC1-CC12 (checked, unchanged).
-->
<!-- SYNC IMPACT REPORT - Constitution 1.4.1
Version: 1.4.0 → 1.4.1
Bump Type: PATCH (wording only; no principle changed, none removed)
Sections Modified (1.4.1):
  - Code Review & Compliance: the twelve "automatic block" rules are tagged CC1–CC12; each
    names the check that enforces it or is marked Guidance. Audit table:
    docs/harness/constitution-checks.md (#1487).
  - Governance, Version & Tagging Enforcement: reworded to match release-please.
Prior report (1.4.0):
Version: 1.3.1 → 1.4.0
Bump Type: MINOR (new principle; no existing principle changed)
Principles Added:
  - VII. Ledger Boundary — the Ledger agent's relationship to Finance Sentry is
    fixed as three clauses: MCP is Ledger's only tool surface; the hook payload
    carries ids only; no endpoint may name Ledger. Ruled by Denys 2026-09-17 with
    the Ledger heartbeat design calls; landed ahead of the wake dispatcher auth
    work, the detectors and the Events module that depend on it.
Sections Modified:
  - Code Review & Compliance: added an automatic-block trigger for changes that
    breach Principle VII.
Follow-up TODOs:
  - Sweep remaining bank-sync components (connect-account, transaction-list,
    sync-status) to ConnectStore / TransactionsStore per Principle VI.
  - Repair or remove stale Playwright integration tests under
    frontend/tests/integration/bank-sync/.
Prior report (1.3.1, 1.3.0, 1.2.1 → 1.1.1 → 1.1.0) retained in git history.
-->

# Finance Sentry Constitution

## Core Principles

### I. Modular Monolith Architecture

All backend services MUST be organized as a modular monolith using ASP.NET Core 10 with
domain-driven design. Each financial integration (banks, brokers, crypto) is a distinct,
self-contained module with clear contracts. Modules communicate through well-defined
service boundaries, never coupling directly to external APIs.

All external service integrations (bank APIs, broker APIs, crypto exchanges) MUST be
accessed via a domain-defined interface (e.g., `IBankProvider`, `IBrokerAdapter`).
No module may reference a concrete external adapter directly — concrete implementations
are registered in Infrastructure and resolved via dependency injection. This ensures
each integration is independently swappable, mockable in tests, and replaceable without
changing module business logic.

Modules are independently testable. They deploy together as one monolith.

### II. Code Quality Enforcement (NON-NEGOTIABLE)

Strict code quality is non-negotiable. Backend: zero-warning builds
(`TreatWarningsAsErrors` and `EnforceCodeStyleInBuild` in `backend/Directory.Build.props`), enforced
by Backend CI. Frontend: ESLint and Prettier through `frontend/eslint.config.mjs` (the shared
`@lifekit-hq/config` base plus this repository's rules), TypeScript strict mode from the same shared
base config, enforced by Frontend CI. Staged frontend files are linted at commit (`.husky/pre-commit`);
backend tests run in the pre-push hook and backend builds in CI. A violation blocks merge until fixed.

**Frontend ESLint — mandatory before any code is committed:** every Angular TypeScript file written or
modified passes `npx eslint <path>` with zero errors before the task is marked complete. This repository
adds these rules on top of the shared base (`frontend/eslint.config.mjs`):
- `structure/file-per-concept` — components and services hold no interface or constant definitions
- `utils/utils-class` — `*.utils.ts` files are classes with `public static` methods
- `providers/provider-extraction` — custom providers live in `core/providers/*.provider.ts`
- `boundary/shared-boundary` — a module never imports a model, type, enum or utility from another module
- `composition/no-component-state`, `composition/no-set-interval`, `composition/no-error-code-ladder` — Principle VI
- `lifekit/no-local-currency-format`, `money/money-pipe-location`, `fns/money-inputmode` — money display and input
- component selector prefix `fns`

Run `eslint --fix` for import order and formatting; do not hand-format multi-line ternaries.

**Workflow**: after writing each TypeScript file, run `npx eslint <file>` and fix all errors before proceeding.

**Backend C# Quality — mandatory build gate:**
Every C# file written or modified MUST produce zero `dotnet build` warnings before the task is marked
complete. `TreatWarningsAsErrors` is on in `backend/Directory.Build.props`, so any warning fails the build
and blocks the PR. Nullable warnings are resolved, never suppressed with `!` without an explanatory
comment. The repository has no `.editorconfig`: the analyzer severities are the .NET SDK defaults plus what
the project sets. Use the `csharp-quality` skill for batch cleanup.

**Workflow**: after writing each C# file, run `dotnet build backend/` and fix all
warnings before proceeding.

### III. Multi-Source Financial Integration

The system MUST reliably aggregate data from multiple financial sources: bank APIs,
Interactive Brokers, Binance, and others. Each integration module MUST have isolated
data synchronization, error handling, and retry logic. Data consistency across sources
is verified through reconciliation tasks. APIs are treated as potentially unreliable—
failures are graceful.

### IV. AI-Driven Analytics & Insights

AI analysis is the core value proposition. Portfolio analysis, risk assessment, and
forecasts must be AI-backed. LLM integration (via documented API patterns) generates
asset reports and portfolio-level insights. Analytical results are cached and versioned.
Both individual asset and portfolio-level analytics require AI summarization and
recommendations.

### V. Security-First Financial Data Handling

All financial data is encrypted at rest and in transit. Authentication is enforced at
API boundary and per-module. User data isolation is absolute—queries, caching, and
reports must be user-scoped. Secrets are never logged. Data access is observable through
the application logs and metrics. No shortcuts on security—violations require explicit team lead approval.

**Token storage (non-negotiable):** no token is readable by JavaScript. The backend sets the access
and refresh tokens as HttpOnly, SameSite=Strict cookies (`AuthCookies`; `Secure` in production, where the
name carries the `__Host-` prefix). The SPA holds no token. When a request is refused, the auth interceptor
renews the session through `/api/v1/auth/refresh`. Any regression (a token written to `localStorage`,
`sessionStorage` or a signal) blocks merge.

### VI. Frontend State & Composition Discipline (NON-NEGOTIABLE)

Frontend architecture enforces a strict separation between UI and business logic.
Components are declarative; state, side effects, and cross-cutting resolution live
in dedicated layers. Violations block PR merge.

**1. State lives in NgRx SignalStore, not components.**
Any non-trivial feature state MUST be held in a `signalStore()` under
`frontend/src/app/modules/<feature>/store/`. The store MUST be split across five files:

- `<name>.state.ts` — state interface, literal unions, initial state
- `<name>.computed.ts` — derivations (`isLoading`, `errorMessage`, selectors)
- `<name>.methods.ts` — synchronous `patchState` mutations only
- `<name>.effects.ts` — `rxMethod`s for HTTP/async and hooks for router/signal effects
- `<name>.store.ts` — `signalStore(...)` composition

Components MUST NOT hold `isLoading`/`errorMessage`/fetched-data fields, MUST NOT
subscribe to observables, MUST NOT use `setInterval` (use `timer(...)` in an
`rxMethod`), and MUST NOT parse query params or run `ngOnInit` side effects.
Component responsibilities are limited to: form definitions, template bindings to
store signals, and one-line dispatch handlers. App-scope stores use
`{providedIn: 'root'}`; page-scope stores are provided at the component level.

**2. Custom providers are extracted as `provide*()` factories.**
Any provider beyond Angular's built-in `provideX()` helpers (custom `ErrorHandler`,
custom injection tokens, `APP_INITIALIZER`, class-based `HTTP_INTERCEPTORS`, etc.)
MUST be extracted to `frontend/src/app/core/providers/<name>.provider.ts` as a
function returning `EnvironmentProviders` via `makeEnvironmentProviders(...)`. One
concern per file. `app.config.ts` lists `provide*()` calls only — no inline entries.
Feature-scoped providers live under `modules/<feature>/providers/`.

**3. Error-code → user-message resolution is centralized.**
The library `@lifekit-hq/ui` owns the mechanism (`ERROR_MESSAGES` injection
token + `ErrorMessageService.resolve(code)`). The app owns the data
(`src/app/core/errors/error-messages.registry.ts`). Components and stores MUST
NOT contain `if/else` ladders mapping `errorCode` to messages. A new backend
`errorCode` MUST be added to the registry in the same PR that introduces it.
Store computeds delegate to `ErrorMessageService.resolve(code)` and fall back to
a single feature-specific default string when the resolver returns `null`.

**4. UI library discipline (existing, reinforced).**
Any UI primitive used by the app MUST come from `@lifekit-hq/ui`. Raw `<input>`,
`<button>`, `<div class="error">` are forbidden when a `cmn-*` equivalent exists.
New primitives are added to the library first, never directly to `frontend/`.

**5. File organization: one concept per file; cross-module code in `shared/`.**
In Angular modules, each concept type has exactly one canonical home — no exceptions:
- Interfaces / types → `models/*.model.ts` or `models/*.types.ts`
- Constants → `*.constants.ts` adjacent to the consumer
- Component class → `*.component.ts` — no inline interface or constant definitions
- Service class → `*.service.ts` — no inline interfaces; import from model files
- Validators → `<feature>/validators/*.validator.ts`

Anything consumed by more than one feature module MUST live in
`frontend/src/app/shared/`. Placing cross-module types, utilities, or enums inside a
feature folder is a violation. Duplicating helpers across feature modules is a violation.
Mixing an interface definition into a component or service file is a violation.
All three block PR merge. Use the `frontend-code-quality` skill for audit sweeps.

### VII. Ledger Boundary (NON-NEGOTIABLE)

Finance Sentry owns the data and the events; the Ledger agent reads them. The
dependency is one-way and the boundary is fixed by three clauses:

1. **MCP is Ledger's only tool surface.** Every read Ledger performs against Finance
   Sentry goes through the `FinanceSentry.Mcp` tool surface. No REST endpoint, direct
   database access, or other channel is offered to Ledger as a tool.
2. **The hook payload carries ids only.** The event push from Finance Sentry to Ledger
   (the OpenClaw hook) contains identifiers — event id, kind, user id, entity ids — and
   nothing else. Ledger resolves what an id means by reading back through MCP; no
   amounts, names, narrative or other domain content ride on the hook.
3. **No endpoint may name Ledger.** No API route, MCP tool, job or payload field is
   named after Ledger or any other consumer. Finance Sentry surfaces are named for the
   domain concept they expose, so any reader can consume them and Ledger stays
   replaceable.

## Tech Stack Minimums

**Backend**: .NET 10, ASP.NET Core with OpenAPI (Swagger UI at `/swagger`)
**Frontend**: Angular 22, TypeScript with strict mode, standalone components, NgRx SignalStore
(`@ngrx/signals`) for state, RxJS for async primitives, `@lifekit-hq/ui` as the UI primitive library
**Database**: PostgreSQL 14
**Background jobs**: Hangfire on PostgreSQL, hosted in the API process; no message broker
**Containerization**: Docker for all services; Docker Compose for local development and the production stack
**AI/LLM**: the Agent module's Anthropic loop; embeddings through a configured service; prompts and
request patterns live in code and are documented where they are used
**Testing**: xUnit for backend, Vitest and Playwright for frontend
**Monitoring**: Serilog structured logs; Prometheus-format metrics at `/metrics` on the gateway and MCP host

*Non-negotiable versions*: .NET 10+, Angular 22+, PostgreSQL 14+. Downgrades require team lead approval.

## Development Workflow & Quality Gates

### Branching Strategy

All work MUST follow per-task feature branching discipline:

- **Branch Naming**: `<type>/<issue#>-<slug>`, the type a conventional-commit type, created so the
  branch links to its issue (see the naming table in `docs/claude/app-state.md`)
- **Isolation**: Each task/story gets a dedicated branch from the current `main` or
  feature branch parent
- **Per-Task Branching**: Do NOT commit multiple independent tasks to a single branch.
  Each logical task/story must have its own branch for independent review and potential
  rollback
- **Lifecycle**:
  1. Create branch from `main` (or current feature parent if sub-task)
  2. Implement task, pass all tests, update versions if required (see Versioning &
     Tagging Policy)
  3. Open PR to `main` (or parent feature branch)
  4. Pass CI/CD (linting, tests, coverage)
  5. Code review approval (MUST verify compliance with Principles I–VII)
  6. Merge to `main`
  7. **Delete branch immediately after merge** (enforce via GitHub setting:
     "Automatically delete head branches")
  8. **Create new branch from updated `main`** if continuing work on next task

### Code Review & Compliance

Every PR MUST verify compliance with Core Principles I–VII. Each rule below is tagged
`CC1`–`CC12`; `docs/harness/constitution-checks.md` holds one row per tag with the check that
enforces it today. A rule that names a check is enforced by that check: a failing check blocks
merge. A rule marked **Guidance** has no check: the author confirms it before opening the PR and
the reviewer confirms it during review, and a violation found there is fixed before merge.

- CC1 Linters: frontend ESLint and format (`Lint code`, `Format check` in the `frontend-checks`
  job, Frontend CI) and backend analyzers (`dotnet build`, Backend CI) must pass. Enforced.
- CC2 Tests: business logic ships with tests (Testing Discipline). Guidance. Only a coverage
  floor is automatic (`Enforce coverage ratchet floor` in Backend CI, `test:ci` in Frontend CI),
  and it does not detect a missing or incomplete test for a given change.
- CC3 Data handling: personal and financial data is encrypted per Principle V. Guidance.
- CC4 Module coupling: a module depends on Core and Infrastructure, never on another module.
  Enforced by `ModuleBoundaryTests` and `NamespaceBoundaryTests`.
- CC5 External integrations are reached through a domain interface (Principle I). Guidance.
- CC6 Frontend state and composition (Principle VI): custom providers live under
  `core/providers/`, enforced by the `providers/provider-extraction` ESLint rule (#1499).
  Feature state held in a component, `setInterval` polling and inline error-code ladders are
  enforced by the `composition/no-component-state`, `composition/no-set-interval` and
  `composition/no-error-code-ladder` ESLint rules (#1506).
- CC7 Interfaces and constants stay out of component and service files (Principle VI.5).
  Enforced by the `structure/file-per-concept` ESLint rule (#1496).
- CC8 A type, utility or enum used across modules lives in `shared/` (Principle VI.5).
  Enforced by the `boundary/shared-boundary` ESLint rule (#1505): a module never imports a
  model, type, enum or utility file from another module.
- CC9 Backend `dotnet build` warnings are resolved (Principle II). Enforced by
  `TreatWarningsAsErrors` in `backend/Directory.Build.props` (#1478), built in Backend CI.
- CC10 Ledger gets no tool surface other than MCP, a hook payload carries only ids, and no
  endpoint, tool or field is named after Ledger (Principle VII). Enforced by
  `LedgerBoundaryTests` (Backend CI, `FinanceSentry.Tests.Unit`, #1507): route templates, MCP tool and
  parameter names and the wake payload keys. Three legacy tool names are listed in the test until renamed. The MCP-only clause is Guidance.
- CC11 Version bumps: `release-please` owns them through the release PR (Weekly Release workflow
  and the `lifekit-release-bot` token); never hand-bump. The author's part is a conventional
  commit type that carries the highest-ranked type of the branch. Guidance (see Versioning &
  Tagging Policy).
- CC12 Tags: created by the release automation after the release PR merges; never tag by hand.
  Guidance (see Versioning & Tagging Policy).

Code review checklist includes security, testability, adherence to modular boundaries,
and version/tagging compliance.

### Testing Discipline

- **Unit Tests**: Required for all business logic. Backend CI enforces a line-coverage ratchet floor
  (`Enforce coverage ratchet floor` in `backend-ci.yml`, 25%), which only moves up; the 80% target in
  Principle II is the destination and is not yet enforced. Frontend CI runs its coverage gate in `test:ci`.
- **Integration Tests**: Required for inter-module contracts and API boundaries
- **Contract Tests**: Two mandatory categories:
  1. **External API contracts**: Required for every integration with an external service
     (banks via Plaid, Interactive Brokers, Binance, etc.). Tests validate that the
     external API still conforms to the shape the domain interface expects.
  2. **REST endpoint contracts**: Required for every REST endpoint exposed by the
     backend. Tests validate request/response schema and status codes independently
     of business logic. Each new endpoint MUST ship with a corresponding contract test
     in the same PR.
- **Test-First** (Guidance): Tests written and passing BEFORE feature implementation (TDD)
- All tests must run in CI/CD pipeline; red pipeline blocks merge

### Versioning & Tagging Policy

release-please owns versions and tags (CC11, CC12). Its config is `release-please-config.json`, release
type `simple`: one version for the repository, written to `version.txt`, `frontend/package.json`,
`backend/src/FinanceSentry.API/FinanceSentry.API.csproj` and
`frontend/src/app/shared/constants/version/version.constants.ts`, released as one `vX.Y.Z` tag. Authors do
not bump versions by hand. The commit types decide the bump, and a pull request title carries the highest
type among its commits (see `docs/claude/app-state.md`). The Weekly Release workflow merges the release PR.

### Deployment Process

1. Feature branch → pull request. Checks: Frontend CI, Backend CI, the standard check and the secrets scan.
2. Code review, then merge to `main` (squash).
3. Docker Build publishes the images for that commit; Deploy to VPS deploys that commit's SHA on the
   self-hosted runner. Every merge to `main` deploys.
4. The post-deploy live smoke runs the journeys listed in `AGENTS.md`.

Rollback: run Deploy to VPS with the `sha` input set to the commit to restore.

## Governance

The constitution supersedes all other development practices. Amendments require
documentation of rationale, impact on current tasks, and approval by team lead (Denys).

**Compliance Enforcement**: All PRs are subject to automated compliance checks (linting,
tests, security, version bumps, tagging) and manual verification per architecture.
Violations require explicit remediation or team lead approval.

**Principles Trump Convenience**: When speed conflicts with a principle, the principle
wins. Exceptions are documented and tracked.

**Branch Discipline**: Per-task branching is MANDATORY. Mixed multi-task branches
require explicit team lead approval (rare exception for coordinated refactors).

**Version & Tagging Enforcement**: Version bumps and tags come from release automation
(`release-please`), not from a per-PR check; Code Review & Compliance rules CC11 and CC12
say what the author and reviewer confirm.

**Version Policy**:
- MAJOR bump for principle additions/removals or backward-incompatible API changes
- MINOR bump for new principles/sections or new API endpoints
- PATCH bump for clarifications, typos, or API bug fixes
- Each version change increments **Last Amended** date (ISO format)
- Applies to both constitution versioning and feature versioning (frontend/backend)

**Version**: 1.4.2 | **Ratified**: 2026-03-21 | **Last Amended**: 2026-12-21
