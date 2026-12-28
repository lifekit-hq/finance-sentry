#!/usr/bin/env bash
# Reproduces one provider's sync against its sandbox (or recorded replies) the way the nightly
# workflow runs it: scripts/sandbox-sync.sh monobank
# Needs dotnet 10, docker (a throwaway Postgres) and python3. The scrubbed API log lands in
# ./sandbox-logs/<provider>.log. Provider keys come from the environment (see docs/sandbox-sync.md).
set -euo pipefail
exec python3 "$(dirname "${BASH_SOURCE[0]}")/sandbox/sync.py" "$@"
