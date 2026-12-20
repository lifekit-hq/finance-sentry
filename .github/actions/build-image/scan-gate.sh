#!/usr/bin/env bash
# Fails the image build on each fixable HIGH/CRITICAL finding in a Trivy JSON report.
#
# Usage: scan-gate.sh <trivy-json-report> <image>
#
# Trivy's Alpine advisories carry no architecture, so a fix Alpine has built for x86_64 but not yet
# for aarch64 counts as fixed, and --ignore-unfixed still fails every arm64 build on it: no
# `apk upgrade` can install a package the image's own repository does not carry. For each OS-package
# finding this script asks the image's repositories whether any version at or above the fixed one is
# available for the image's architecture. Only then does the finding block; otherwise it is reported
# as a warning and blocks again on the first build after the repository catches up. Findings outside
# OS packages (.NET and npm dependencies) always block.
set -euo pipefail

report=$1
image=$2

mapfile -t findings < <(jq -r '
  .Results[]? | .Class as $class | .Vulnerabilities[]?
  | [$class, .PkgName, .InstalledVersion, (.FixedVersion // ""), .VulnerabilityID, .Severity] | @tsv
' "$report")

if [ "${#findings[@]}" -eq 0 ]; then
  echo "Trivy reports no fixable HIGH/CRITICAL finding in $image."
  exit 0
fi

# "<package> <fixed version>" pairs to look up, one per OS-package finding. A fixed version can list
# several releases ("1.2.3-r1, 1.2.4-r0"); the lowest one is enough for this branch's repository.
os_pairs=()
for row in "${findings[@]}"; do
  IFS=$'\t' read -r class pkg _ fixed _ _ <<<"$row"
  if [ "$class" = "os-pkgs" ]; then
    os_pairs+=("$pkg" "${fixed%%,*}")
  fi
done

declare -A available=()
if [ "${#os_pairs[@]}" -gt 0 ]; then
  # Runs as root with the shell as entrypoint: the runtime images end on a non-root user and a
  # service entrypoint. A failed index refresh exits non-zero, so the gate fails closed.
  lookup=$(docker run --rm --user 0 --entrypoint /bin/sh "$image" -c '
    apk update -q >/dev/null || exit 3
    while [ "$#" -gt 0 ]; do
      pkg=$1 fixed=$2
      shift 2
      found=no
      for version in $(apk policy "$pkg" 2>/dev/null | sed -n "s/^  \([^ ]*\):\$/\1/p"); do
        case $(apk version -t "$version" "$fixed") in
          ">" | "=") found=$version ;;
        esac
      done
      printf "%s %s %s\n" "$pkg" "$fixed" "$found"
    done
  ' gate "${os_pairs[@]}")
  while read -r pkg fixed found; do
    available["$pkg $fixed"]=$found
  done <<<"$lookup"
fi

blocking=0
for row in "${findings[@]}"; do
  IFS=$'\t' read -r class pkg installed fixed id severity <<<"$row"
  if [ "$class" = "os-pkgs" ]; then
    found=${available["$pkg ${fixed%%,*}"]:-}
    if [ -z "$found" ]; then
      echo "::error::$id ($severity) in $pkg: no repository answer for this package"
      blocking=$((blocking + 1))
    elif [ "$found" = "no" ]; then
      echo "::warning::$id ($severity) in $pkg $installed: fixed in $fixed, not yet built for this image's architecture; allowed until it is"
    else
      echo "::error::$id ($severity) in $pkg $installed: fixed in $fixed, and $found is available; the image did not install it"
      blocking=$((blocking + 1))
    fi
  else
    echo "::error::$id ($severity) in $pkg $installed ($class): fixed in $fixed"
    blocking=$((blocking + 1))
  fi
done

if [ "$blocking" -gt 0 ]; then
  echo "$blocking fixable HIGH/CRITICAL finding(s) in $image."
  exit 1
fi
echo "No fixable HIGH/CRITICAL finding in $image for its architecture."
