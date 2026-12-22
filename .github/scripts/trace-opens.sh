#!/usr/bin/env bash
# Runs a command under strace and appends every file it and its children opened to a trace log, which
# check-test-inputs.sh reads. Exits with the command's own status.
#
# Usage: trace-opens.sh <trace-log> <command> [arguments]
#
# --seccomp-bpf stops only on the traced open calls, so the command runs at full speed. -y prints each opened
# file's resolved path, the part check-test-inputs.sh reads. -A appends, so the steps of one job share a log.
set -euo pipefail

log="${1:?usage: trace-opens.sh <trace-log> <command> [arguments]}"
shift
exec strace -f --seccomp-bpf -qq -y -A -e trace='/^open(at2?)?$' -e status=successful -o "$log" "$@"
