#!/usr/bin/env bash
# Records every file opened on the checkout's filesystem between `start` and `stop`, for check-test-inputs.sh.
# The log holds the opens of every process on that filesystem in that window, so it is a superset of the
# traced steps' own reads.
#
# Usage: trace-opens.sh start <trace-log>
#        trace-opens.sh stop <trace-log>
#
# fatrace reads the kernel's fanotify open events and never stops the processes it watches. strace (ptrace)
# stops each traced process on every open: it slowed the Playwright e2e tests by half and once failed mid-run
# under Chromium (ptrace(PTRACE_LISTEN): Input/output error), which failed the step.
set -euo pipefail

usage="usage: trace-opens.sh start|stop <trace-log>"
cmd="${1:?$usage}"
log="${2:?$usage}"
pidfile="$log.pid"

case "$cmd" in
  start)
    command -v fatrace > /dev/null || {
      sudo apt-get update -qq && sudo apt-get install -y -qq --no-install-recommends fatrace
    }
    cd "$(git rev-parse --show-toplevel)"
    # -c: the checkout's filesystem only; -f O: opens only. stdbuf line-buffers the log, so the probe below sees
    # the first event fatrace writes; with -o it would sit in a buffer.
    sudo sh -c 'stdbuf -oL fatrace -c -f O > "$1" 2> "$1.err" & echo $! > "$2"' _ "$log" "$pidfile"
    probe="$log.probe"
    : > "$probe"
    for _ in $(seq 50); do
      cat "$probe" > /dev/null
      if grep -qF "$probe" "$log"; then
        echo "fatrace is recording opens to $log"
        exit 0
      fi
      sleep 0.2
    done
    echo "fatrace reported no open of $probe within 10 s:" >&2
    cat "$log.err" >&2
    exit 1 ;;
  stop)
    pid=$(cat "$pidfile")
    sudo kill -INT "$pid"
    for _ in $(seq 50); do
      if ! sudo kill -0 "$pid" 2> /dev/null; then
        echo "fatrace stopped after $(wc -l < "$log") open events"
        exit 0
      fi
      sleep 0.2
    done
    echo "fatrace did not stop within 10 s" >&2
    exit 1 ;;
  *)
    echo "$usage" >&2
    exit 2 ;;
esac
