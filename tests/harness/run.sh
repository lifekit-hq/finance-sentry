#!/usr/bin/env bash
# Runs the harness tests: Claude Code hooks (blocked + allowed case per hook), the outer-loop attribution script, the gate-contract document check, the rigor-lane table check, the constitution "automatic block" check, the new-test check (#1615, which also runs in backend-ci.yml) and the backend test-input check (.github/scripts/check-test-inputs.sh). No model call, no network.
set -euo pipefail
exec python3 -m unittest discover -v -s "$(dirname "${BASH_SOURCE[0]}")" -p 'test_*.py'
