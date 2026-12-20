#!/usr/bin/env bash
# Runs the harness tests: Claude Code hooks (blocked + allowed case per hook), the outer-loop attribution script, the gate-contract document check, the rigor-lane table check, the constitution "automatic block" check and the new-test check (#1615, which also runs in backend-ci.yml). No model call, no network.
set -euo pipefail
exec python3 -m unittest discover -v -s "$(dirname "${BASH_SOURCE[0]}")" -p 'test_*.py'
