#!/usr/bin/env bash
# Pushes the scanned image as :<sha>, and as :main while <sha> is still the head of main.
#
# Usage: push-image.sh <image> <sha>
#
# Right after Docker uploads a blob it asks the registry whether the blob is there, and stops the
# push with a bare "unknown blob" when the answer is 404. ghcr.io sometimes gives that 404 for the
# image config it has just accepted, so each push is tried again after a pause; layers already
# uploaded are not sent again. A push that still fails after the last pause fails the job.
set -euo pipefail

image=$1
sha=$2

# Seconds to wait before each further attempt. ghcr answers the same blob correctly within a few
# seconds: the :main push that follows a successful :<sha> push finds every blob already there.
pauses=(10 30)

push() {
  local ref=$1 attempt=1
  until docker push "$ref"; do
    if [ "$attempt" -gt "${#pauses[@]}" ]; then
      echo "::error::docker push $ref failed on all $attempt attempts"
      return 1
    fi
    echo "::warning::docker push $ref failed on attempt $attempt; trying again in ${pauses[attempt - 1]}s"
    sleep "${pauses[attempt - 1]}"
    attempt=$((attempt + 1))
  done
}

push "$image:$sha"
head=$(git ls-remote origin refs/heads/main | cut -f1)
if [ "$head" = "$sha" ]; then
  push "$image:main"
else
  echo "Skipping :main: $sha is no longer the head of main ($head)"
fi
