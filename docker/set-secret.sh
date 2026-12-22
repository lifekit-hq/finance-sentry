#!/usr/bin/env bash
# Write or compare values in docker/.env.sops from an approved Infinitary Secrets run.
#
#   docker/set-secret.sh --publish [--add] <NAME>...
#   docker/set-secret.sh --check [--names-to <path>] <NAME>...
#
# The age key comes from SOPS_AGE_KEY and each value from the environment variable of its NAME,
# so the values and the key reach this script only through the run (docs/secrets.md,
# "Replacing a value"). --publish rewrites those entries and nothing else: no git, no network.
# --add also appends a NAME the file does not hold yet. --check writes nothing to the file and
# compares; --names-to writes the names that differ, never a value, to a path that does not exist.
# An approved run's output never reaches the caller, so the exit code is the answer:
#   0 done (check: every value is equal)   2 usage
#   10 no SOPS_AGE_KEY                     11 a NAME is unset or empty
#   12 a value has a line break            13 a NAME is not in the file
#   14 SOPS_AGE_KEY does not open the file 15 re-encryption failed its read-back
#   16 no docker/.env.sops in this folder  17 sops is not installed
#   18 --names-to path already exists      20 check: a value differs
#
# The file keeps the recipients .sops.yaml names; this script never changes them.
# Run it from the root of a checkout (an approved run starts from a private copy of the script,
# so the working folder is the checkout, never the folder of $0).
#
# Checked first: lifekit-stack's scripts/set-secret.sh does this for its own two files and is the
# source of this one, but it takes no other file; `sops set` takes the value as an argument, and
# its --value-stdin needs sops 3.11 while the host runs 3.9.1. Open-source verdict: not a
# candidate (test 4 fails: it is tied to this repository's file, names and docs).

set -euo pipefail
set +x
umask 077

fail() {
  local code="$1"
  shift
  echo "set-secret: $*" >&2
  exit "${code}"
}

mode="${1:-}"
case "${mode}" in
  --publish|--check) shift ;;
  *) fail 2 "usage: set-secret.sh --publish [--add] <NAME>... | --check [--names-to <path>] <NAME>..." ;;
esac

add=0
names_to=""
while [[ $# -gt 0 ]]; do
  case "$1" in
    --add) [[ "${mode}" == --publish ]] || fail 2 "--add goes with --publish"; add=1; shift ;;
    --names-to)
      [[ "${mode}" == --check && -n "${2:-}" ]] || fail 2 "--names-to <path> goes with --check"
      names_to="$2"; shift 2 ;;
    *) break ;;
  esac
done
[[ $# -gt 0 ]] || fail 2 "name at least one NAME"

[[ -n "${SOPS_AGE_KEY:-}" ]] || fail 10 "SOPS_AGE_KEY is not set"
declare -A wanted=()
for name in "$@"; do
  [[ "${name}" =~ ^[A-Z][A-Z0-9_]*$ && "${name}" != SOPS_* ]] || fail 2 "NAME must look like JWT_SECRET"
  [[ -n "${!name:-}" ]] || fail 11 "${name} is unset or empty in the environment"
  [[ "${!name}" != *$'\n'* && "${!name}" != *$'\r'* ]] || fail 12 "${name} has a line break"
  wanted["${name}"]=1
done

file=docker/.env.sops
[[ -s "${file}" && -f .sops.yaml ]] || fail 16 "no ${file} here; run from the root of the checkout"
PATH="${PATH}:${HOME:-}/.local/bin"
command -v sops >/dev/null 2>&1 || fail 17 "sops not on PATH"

# sops also tries a key file at its default location, so a wrong SOPS_AGE_KEY would pass wherever
# an operator's key file sits. An empty config home leaves the given key as the only one.
unset SOPS_AGE_KEY_FILE SOPS_AGE_KEY_CMD
SCRATCH="$(mktemp -d)"
trap 'rm -rf -- "${SCRATCH}"' EXIT
export XDG_CONFIG_HOME="${SCRATCH}"

plain="$(sops -d --input-type dotenv --output-type dotenv "${file}" 2>/dev/null)" \
  || fail 14 "SOPS_AGE_KEY does not open ${file}"
# Infinitary hands an existing path to a run as a read-only private copy, where the names would
# never reach the caller.
[[ -z "${names_to}" || ! -e "${names_to}" ]] || fail 18 "${names_to} already exists; name a fresh path"
[[ -z "${names_to}" ]] || : >"${names_to}"

new=""
differs=0
declare -A seen=()
while IFS= read -r line; do
  name="${line%%=*}"
  if [[ "${line}" == *=* && -n "${name}" && -n "${wanted[${name}]:-}" ]]; then
    seen["${name}"]=1
    if [[ "${mode}" == --publish ]]; then
      line="${name}=${!name}"
    elif [[ "${line}" != "${name}=${!name}" ]]; then
      differs=1
      [[ -z "${names_to}" ]] || printf '%s\n' "${name}" >>"${names_to}"
    fi
  fi
  new+="${line}"$'\n'
done <<<"${plain}"
for name in "$@"; do
  [[ -z "${seen[${name}]:-}" ]] || continue
  if [[ "${mode}" == --check ]]; then
    differs=1
    [[ -z "${names_to}" ]] || printf '%s\n' "${name}" >>"${names_to}"
    continue
  fi
  [[ "${add}" -eq 1 ]] || fail 13 "${name} is not a key in ${file}"
  new+="${name}=${!name}"$'\n'
  seen["${name}"]=1
done

if [[ "${mode}" == --check ]]; then
  [[ "${differs}" -eq 0 ]] || fail 20 "a value differs from ${file}"
  echo "set-secret: every named value equals ${file}"
  exit 0
fi

enc="$(printf '%s' "${new}" | sops -e --config .sops.yaml --filename-override "${file}" \
  --input-type dotenv --output-type dotenv /dev/stdin)" || fail 15 "re-encryption failed; ${file} left untouched"
# Read back with the same key before writing: a file this key cannot open again, or that lost an
# entry, must not replace the current one.
back="$(printf '%s\n' "${enc}" | sops -d --input-type dotenv --output-type dotenv /dev/stdin 2>/dev/null)" \
  || fail 15 "the re-encrypted file does not open with SOPS_AGE_KEY; ${file} left untouched"
[[ "${back}" == "${new%$'\n'}" ]] || fail 15 "the re-encrypted file reads back differently; ${file} left untouched"
printf '%s\n' "${enc}" >"${file}"
echo "set-secret: wrote $# value(s) into ${file}"
