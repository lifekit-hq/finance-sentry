#!/usr/bin/env bash
# Decrypt docker/.env.sops → docker/.env using the age private key at
# SOPS_AGE_KEY_FILE, by default the host's key file ~/.config/sops/age/finance-sentry.agekey.
#
# RUNTIME materialization only: docker compose reads the plaintext docker/.env
# via --env-file. Use this on a fresh clone (or the VPS, though deploy.sh does it
# for you) to produce that file. To EDIT a secret, do NOT decrypt+edit+encrypt —
# use ./docker/secrets-edit.sh (in-place, no plaintext left on disk).
#
# Requires: sops, age, and the age private key whose public counterpart is
# listed in .sops.yaml at the repo root.

set -euo pipefail

cd "$(dirname "$0")/.."

if [[ ! -f docker/.env.sops ]]; then
  echo "error: docker/.env.sops does not exist. Nothing to decrypt." >&2
  exit 1
fi

KEYFILE="${SOPS_AGE_KEY_FILE:-$HOME/.config/sops/age/finance-sentry.agekey}"
if [[ ! -f "$KEYFILE" ]]; then
  echo "error: no age key at $KEYFILE." >&2
  echo "The host's key file comes from an approved run: see docs/secrets.md, \"The deploy key\"." >&2
  echo "An operator with their own key sets SOPS_AGE_KEY_FILE to it (it must be a recipient in .sops.yaml)." >&2
  exit 1
fi

if ! command -v sops >/dev/null 2>&1; then
  echo "error: sops not on PATH. Install from https://github.com/getsops/sops/releases" >&2
  exit 1
fi

if [[ -f docker/.env ]]; then
  echo "warning: docker/.env already exists — overwriting." >&2
fi

SOPS_AGE_KEY_FILE="$KEYFILE" sops --decrypt --input-type dotenv --output-type dotenv docker/.env.sops > docker/.env
chmod 600 docker/.env
echo "wrote docker/.env"
