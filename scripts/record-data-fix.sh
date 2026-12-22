#!/usr/bin/env bash
#
# Records a manual data fix on one or more synced accounts, so each one's sync streak ends today (VISION.md,
# Done measure 1: a manual data fix resets the count). Run it after any change made by hand to an account's
# synced data outside the app: a repair verb, or rows written directly. The owner reopening a retired account
# in the app records its own fix; this is for the rest.
#
# Each argument is a subject id as GET /api/v1/sync-streaks or the get_sync_streaks MCP tool names it: a bank
# account's id, or a broker's or exchange's connection id. Exits 2 for an id that has no recorded sync day.
#
# Runs a throwaway instance of the API inside the already-running container (it does NOT start the web server).
#
# Usage:
#   ./scripts/record-data-fix.sh <subject id> [<subject id>...]
#
# Override the container name with API_CONTAINER=... if it differs.
set -euo pipefail

CONTAINER="${API_CONTAINER:-finance-sentry-api}"

exec docker exec "$CONTAINER" dotnet FinanceSentry.API.dll record-data-fix "$@"
