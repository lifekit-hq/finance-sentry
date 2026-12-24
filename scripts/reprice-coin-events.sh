#!/usr/bin/env bash
#
# One-shot repair of the price stamps on coin subjects' thesis events. Events recorded before every reader quoted a coin
# under its dollar pair (SOL-USD) carry the price of the listed security that shares the coin's symbol (the ETH and XRP
# funds), so a return from one of them to a pair-priced quote compares unrelated instruments. Each stamped event of a
# coin subject gets the pair's price at 00:00 UTC on its day (the latest daily close at or before the event); its SPY
# price was quoted live and stays. Pending events are left to the weekly snapshot job's backfill.
#
# Default is a DRY RUN: prints every stamped coin event, subject price old against new, and writes nothing (no backup
# table either). --apply copies the original rows to research.thesis_events_backup_coin_pair first, then re-prices them
# in one transaction. Idempotent: a second --apply finds every event at the pair's price and changes nothing. --undo
# copies the backed-up prices back onto their events.
#
# Runs a throwaway instance of the API inside the already-running container (it does NOT start the web server).
#
# Usage:
#   ./scripts/reprice-coin-events.sh            # dry run
#   ./scripts/reprice-coin-events.sh --apply    # do it
#   ./scripts/reprice-coin-events.sh --undo     # put the original prices back
#
# Override the container name with API_CONTAINER=... if it differs.
set -euo pipefail

CONTAINER="${API_CONTAINER:-finance-sentry-api}"

exec docker exec "$CONTAINER" dotnet FinanceSentry.API.dll reprice-coin-events "$@"
