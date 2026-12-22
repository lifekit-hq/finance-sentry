#!/usr/bin/env bash
# Exercises docker/set-secret.sh on a scratch checkout with throwaway age keys: the approved-run
# publish and check modes of docs/secrets.md, "Replacing a value". Needs sops and age-keygen.
#
# Usage: test-set-secret.sh [repo-root]
set -euo pipefail

root="${1:-$(git rev-parse --show-toplevel)}"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

fail() { echo "FAIL: $1" >&2; exit 1; }
command -v sops >/dev/null && command -v age-keygen >/dev/null || fail "sops and age-keygen are required"

age-keygen -o "$work/a.key" 2>/dev/null
age-keygen -o "$work/b.key" 2>/dev/null
age-keygen -o "$work/other.key" 2>/dev/null
ra="$(age-keygen -y "$work/a.key")"
rb="$(age-keygen -y "$work/b.key")"

repo="$work/repo"
mkdir -p "$repo/docker" "$repo/scripts"
printf 'creation_rules:\n  - path_regex: docker/\\.env(\\.sops)?$\n    age: >-\n      %s,\n      %s\n' "$ra" "$rb" > "$repo/.sops.yaml"
printf 'JWT_SECRET=one\nMCP_TOKEN=tok-old\nAUTH_OWNER_EMAIL=a@example.test\n' > "$work/plain.env"
( cd "$repo" && SOPS_AGE_KEY_FILE="$work/a.key" sops -e --config .sops.yaml --filename-override docker/.env.sops \
    --input-type dotenv --output-type dotenv "$work/plain.env" > docker/.env.sops )

reads() { SOPS_AGE_KEY_FILE="$1" sops -d --input-type dotenv --output-type dotenv "$repo/docker/.env.sops"; }
key() { grep -v '^#' "$1" | grep AGE-SECRET-KEY; }
run() { # <key file> <env assignments...> -- <script args...>; the caller's exit code is the answer
  local k="$1"; shift
  local envs=()
  while [[ "$1" != -- ]]; do envs+=("$1"); shift; done; shift
  ( cd "$repo" && env -i PATH="$PATH" HOME="$work/home" ${k:+SOPS_AGE_KEY="$(key "$k")"} "${envs[@]}" \
      bash "$root/docker/set-secret.sh" "$@" >/dev/null 2>&1 )
}
code() { set +e; "$@"; local c=$?; set -e; echo "$c"; }
expect() { [[ "$(code run "${@:2}")" == "$1" ]] || fail "$1 expected: ${*:2}"; }

expect 0 "$work/a.key" MCP_TOKEN=tok-new -- --publish MCP_TOKEN
reads "$work/b.key" | grep -qx 'MCP_TOKEN=tok-new' || fail "publish: the second recipient cannot read the new value"
reads "$work/a.key" | grep -qx 'JWT_SECRET=one' || fail "publish: another value changed"
reads "$work/a.key" | grep -qx 'AUTH_OWNER_EMAIL=a@example.test' || fail "publish: another value changed"
grep -q "$ra" "$repo/docker/.env.sops" && grep -q "$rb" "$repo/docker/.env.sops" || fail "publish: recipients changed"

expect 0 "$work/a.key" MCP_TOKEN=tok-new -- --check MCP_TOKEN
expect 20 "$work/a.key" MCP_TOKEN=other -- --check MCP_TOKEN
names="$work/names"
expect 20 "$work/a.key" MCP_TOKEN=other -- --check --names-to "$names" MCP_TOKEN
[[ "$(cat "$names")" == MCP_TOKEN ]] || fail "check: --names-to must hold the differing name only"
expect 18 "$work/a.key" MCP_TOKEN=other -- --check --names-to "$names" MCP_TOKEN
expect 20 "$work/a.key" NEW_NAME=x -- --check NEW_NAME

before="$(cat "$repo/docker/.env.sops")"
expect 13 "$work/a.key" NEW_NAME=x -- --publish NEW_NAME
expect 14 "$work/other.key" MCP_TOKEN=x -- --publish MCP_TOKEN
expect 10 "" MCP_TOKEN=x -- --publish MCP_TOKEN
expect 11 "$work/a.key" -- --publish MCP_TOKEN
expect 12 "$work/a.key" "MCP_TOKEN=$(printf 'a\nb')" -- --publish MCP_TOKEN
expect 2 "$work/a.key" MCP_TOKEN=x -- --publish
[[ "$(cat "$repo/docker/.env.sops")" == "$before" ]] || fail "a refused publish changed the file"

expect 0 "$work/b.key" NEW_NAME=added -- --publish --add NEW_NAME
reads "$work/a.key" | grep -qx 'NEW_NAME=added' || fail "--add: the new name is missing"

# secrets-decrypt.sh opens the file with the host's key file alone: the home holds no other key.
mkdir -p "$work/home/.config/sops/age" "$repo/docker"
cp "$root/docker/secrets-decrypt.sh" "$repo/docker/"
cp "$work/b.key" "$work/home/.config/sops/age/finance-sentry.agekey"
( cd "$repo" && env -i PATH="$PATH" HOME="$work/home" bash docker/secrets-decrypt.sh >/dev/null 2>&1 ) \
  || fail "secrets-decrypt.sh must decrypt with the key file at its default path"
grep -qx 'NEW_NAME=added' "$repo/docker/.env" || fail "secrets-decrypt.sh wrote the wrong file"

echo "docker/set-secret.sh: ok"
