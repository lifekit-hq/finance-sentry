#!/usr/bin/env bash
# Exercises .github/actions/build-image/push-image.sh against a stub `docker`, `git` and `sleep`, so
# nothing reaches a registry and the test takes no real time. It guards the bug where a main push's
# publish job stopped at `docker push` with a bare "unknown blob": ghcr.io answered 404 for the image
# config it had just accepted, and the build failed and skipped the deploy. The push must
# (1) recover when a push of :<sha> or :main meets that answer once, (2) still fail the job,
# within a bounded wait and with Docker's error shown, when every attempt meets it.
#
# Usage: test-push-image.sh [repo-root]
set -euo pipefail

root="${1:-$(git rev-parse --show-toplevel)}"
script="$root/.github/actions/build-image/push-image.sh"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

image=ghcr.io/lifekit-hq/finance-sentry-api
sha=d91206de46fd1db31451d01a12e5421bc247e46b

mkdir "$work/bin"
# `docker push <ref>` fails with the output of a failed publish job while <ref>'s failure budget
# (a file per tag) lasts, and succeeds afterwards.
cat > "$work/bin/docker" <<'EOF'
#!/usr/bin/env bash
echo "$*" >> "$WORK/docker.log"
tag=${2##*:}
left=$(cat "$WORK/fail-$tag" 2>/dev/null || echo 0)
echo "The push refers to repository [${2%:*}]"
echo "e4314886d3f9: Preparing"
if [ "$left" = forever ] || [ "$left" -gt 0 ]; then
  [ "$left" = forever ] || echo $((left - 1)) > "$WORK/fail-$tag"
  echo "e4314886d3f9: Pushed"
  echo "unknown blob" >&2
  exit 1
fi
echo "e4314886d3f9: Layer already exists"
echo "$tag: digest: sha256:762bfeb47f64121a456673f1f1430d24a03b747a39302a873fd8521cc7cb4fb2 size: 2206"
EOF
cat > "$work/bin/git" <<EOF
#!/usr/bin/env bash
printf '%s\trefs/heads/main\n' "$sha"
EOF
cat > "$work/bin/sleep" <<'EOF'
#!/usr/bin/env bash
echo "$1" >> "$WORK/sleep.log"
EOF
chmod +x "$work/bin/"*

fail() { echo "FAIL: $1" >&2; exit 1; }

# run <failures for :sha> <failures for :main>. Prints the script's exit status; 124 means it did not
# finish, so its retry is unbounded.
run() {
  rm -f "$work"/fail-* "$work"/*.log
  touch "$work/docker.log" "$work/sleep.log"
  echo "$1" > "$work/fail-$sha"
  echo "$2" > "$work/fail-main"
  set +e
  WORK="$work" PATH="$work/bin:$PATH" timeout 30 "$script" "$image" "$sha" > "$work/out" 2>&1
  echo $?
  set -e
}

pushes() { grep -c "^push $image:$1\$" "$work/docker.log" || true; }
slept() { awk '{ s += $1 } END { print s + 0 }' "$work/sleep.log"; }

# 1. Each tag meets one "unknown blob": both are pushed on the next attempt, after a pause.
status=$(run 1 1)
[ "$status" = 0 ] || fail "one unknown blob per tag: push failed (status $status): $(cat "$work/out")"
[ "$(pushes "$sha")" = 2 ] || fail "one unknown blob on :$sha: expected 2 pushes, got $(pushes "$sha")"
[ "$(pushes main)" = 2 ] || fail "one unknown blob on :main: expected 2 pushes, got $(pushes main)"
[ "$(slept)" -gt 0 ] || fail "retried without pausing for the registry"

# 2. Every attempt meets it: the job fails, after a bounded wait, shows Docker's error and never tags :main.
status=$(run forever 0)
[ "$status" != 0 ] || fail "a push that never succeeds must fail the job"
[ "$status" != 124 ] || fail "the push is retried without bound"
[ "$(pushes "$sha")" -ge 2 ] || fail "a failed push of :$sha was not tried again"
[ "$(pushes main)" = 0 ] || fail ":main was pushed although :$sha never was"
[ "$(slept)" -lt 300 ] || fail "a registry that stays broken holds the job for $(slept)s"
grep -q '^unknown blob$' "$work/out" || fail "Docker's error is not shown: $(cat "$work/out")"

echo "push-image.sh: ok (recovers from a transient unknown blob, fails after $(pushes "$sha") attempts and $(slept)s of pauses)"
