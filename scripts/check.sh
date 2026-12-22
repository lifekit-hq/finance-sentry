#!/usr/bin/env bash
# The one local check (AGENTS.md, Commands). It runs the steps the pull request CI runs for the
# harness, the backend and the frontend, in the same order and with the same flags. CI-only steps
# (Docker image builds, the Playwright e2e and screen suites, the live smoke, the secrets scan, the
# shared standard check and the backend and frontend test-input traces) are not here: they need
# containers, a browser pass, the deployed stack or fatrace as root on Linux.
set -euo pipefail

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
cd "$root"

step() { printf '\n==> %s\n' "$*"; }

step "harness hook tests"
tests/harness/run.sh

step "backend: restore in locked mode, build, test"
dotnet restore backend/FinanceSentry.sln --locked-mode
dotnet build backend/FinanceSentry.sln --configuration Release --no-restore
dotnet test backend/FinanceSentry.sln --configuration Release --no-build

cd frontend
step "frontend: install from the lockfile"
npm ci

step "frontend: lint, format, design drift"
npm run lint
npm run format:check
npm run drift

step "frontend: build and browser chrome check"
npm run build
npm run chrome-check

step "frontend: unit tests"
npm run test:ci

printf '\ncheck: passed\n'
