#!/usr/bin/env bash
# Fails when a test run opened a tracked file that changed-areas.sh keeps out of the area whose job ran it:
# a pull request changing only that file would skip the tests that read it. The trace, not a list kept by
# hand, says what the tests read, so a new test reading a new file is caught on its own pull request.
#
# Usage: check-test-inputs.sh <trace-log> <area> <own-workflow-file>
#   <trace-log>  fatrace output of the test run, written by trace-opens.sh start <trace-log> before it and
#                trace-opens.sh stop <trace-log> after it
#   <area>       the changed-areas.sh output that runs those tests, such as backend
#   <own-workflow-file>  passed through to changed-areas.sh, as the job's changes step passes it
set -euo pipefail

usage="usage: check-test-inputs.sh <trace-log> <area> <own-workflow-file>"
log="${1:?$usage}"
area="${2:?$usage}"
own_workflow="${3:?$usage}"
root=$(git rev-parse --show-toplevel)
classifier="$root/.github/scripts/changed-areas.sh"

# fatrace prints the opened file's resolved absolute path after the process and the event types, which it pads
# with spaces: `dotnet(5394): RO  /abs/path`. A process name can hold spaces and parentheses.
read_files=$(sed -nE 's/^.*\([0-9]+\): [A-Z+<>]+ +(\/.*)$/\1/p' "$log" \
  | awk -v p="$root/" 'index($0, p) == 1 { print substr($0, length(p) + 1) }' | sort -u)
tracked=$(comm -12 <(printf '%s\n' "$read_files") <(git -C "$root" ls-files | sort -u))

if [ -z "$tracked" ]; then
  echo "the trace names no tracked file the tests opened, so this check cannot see what they read: $log" >&2
  exit 1
fi

missing=()
while IFS= read -r f; do
  areas=$(printf '%s\n' "$f" | GITHUB_OUTPUT=/dev/null bash "$classifier" "$own_workflow" -)
  case " $areas " in
    *" $area=true "*) ;;
    *) missing+=("$f") ;;
  esac
done <<< "$tracked"

echo "the tests opened $(wc -l <<< "$tracked") tracked files; outside $area/:"
grep -v "^$area/" <<< "$tracked" | sed 's/^/  /' || echo "  none"

if [ ${#missing[@]} -gt 0 ]; then
  echo "::error::$area tests read files that .github/scripts/changed-areas.sh keeps out of the $area area," \
    "so a pull request changing only them would skip these tests. Put each in the $area area there:"
  printf '  %s\n' "${missing[@]}"
  exit 1
fi
echo "changed-areas.sh puts every one in the $area area"
