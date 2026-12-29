#!/bin/sh
# Runs before nginx starts (the image's /docker-entrypoint.d). Writes /tmp/error-reporter.json, what the browser reads
# at start, from the error tracker's DSN in ERRORS_DSN: the image is built once per commit, and the tracker's address
# and key belong to the deploy, not the build. The DSN is public to the pages that load it. A DSN of any other shape,
# or none, writes an empty config: the browser reports nothing. The gateway's Content-Security-Policy allows the
# tracker's origin from the same DSN (GatewaySecurityHeaders).
set -eu

dsn="${ERRORS_DSN:-}"
release="${ERRORS_RELEASE:-}"
json='{}'

# https://<32 hex>@<host>[:<port>]/<project number>, the only shape the tracker issues for a browser.
if printf '%s' "$dsn" | grep -Eq '^https://[0-9a-f]{32}@[A-Za-z0-9.-]+(:[0-9]{1,5})?/[0-9]+$'; then
  release_json=""
  if printf '%s' "$release" | grep -Eq '^[0-9a-f]{7,40}$'; then
    release_json=",\"release\":\"$release\""
  fi
  json="{\"dsn\":\"$dsn\",\"environment\":\"production\"$release_json}"
fi

printf '%s\n' "$json" > /tmp/error-reporter.json
