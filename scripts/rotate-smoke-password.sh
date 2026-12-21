#!/usr/bin/env bash
# Replaces the live smoke user's Logto password and the E2E_LIVE_LOGTO_PASSWORD Actions secret with one
# fresh random value that is never printed, written to disk or passed on a command line (runbook §4).
#
#   bash scripts/rotate-smoke-password.sh <lifekit-stack checkout>
#
# The checkout must hold scripts/identity/logto-admin.py with its set-password command (lifekit-stack
# a8d3b92 or later); it runs in place because it imports logto_core.py from its own folder.
#
# Runs on the host of the production stack: it reads the smoke email from the running api container and
# reaches Logto's Management API on loopback. Needs LOGTO_M2M_APP_ID and LOGTO_M2M_APP_SECRET (the Logto
# Management API app) in the environment, docker, openssl, python3, and gh signed in with admin rights
# on the repository.
#
# Rotate only while deploy.yml calls a smoke workflow that drops failed results holding a smoke secret
# before upload; an older one publishes the new password with the first failed smoke.
#
# Run through a secrets tool that keeps output private, it may show nothing but its exit status, so each
# step has its own:
#   2   usage
#   3   the running api container has no smoke email (Auth__SmokeAccount__Email)
#   4   no password was generated
#   1x  logto-admin.py set-password exited x; Logto keeps the old password unless the verify step failed
#   20  the Actions secret was not set, while Logto already holds the new password: run it again, which
#       sets another new password in both
set -euo pipefail

admin=${1:-}/scripts/identity/logto-admin.py
if [[ $# -ne 1 || ! -f $admin ]]; then
  echo "usage: rotate-smoke-password.sh <lifekit-stack checkout holding scripts/identity/logto-admin.py>" >&2
  exit 2
fi
repo=lifekit-hq/finance-sentry

email=$(docker inspect finance-sentry-api --format '{{range .Config.Env}}{{println .}}{{end}}' |
  sed -n 's/^Auth__SmokeAccount__Email=//p') || exit 3
[[ -n $email ]] || exit 3

# 32 random bytes are 44 base64 characters ending in "="; drawing again until upper case, lower case and
# digits all appear meets a Logto password policy that requires every character type.
password=
for _ in 1 2 3 4 5; do
  candidate=$(openssl rand -base64 32) || exit 4
  if [[ ${#candidate} -eq 44 && $candidate =~ [[:upper:]] && $candidate =~ [[:lower:]] && $candidate =~ [[:digit:]] ]]; then
    password=$candidate
    break
  fi
done
[[ -n $password ]] || exit 4

# The value reaches logto-admin.py through its environment and gh through a pipe from the printf
# builtin, never a process's arguments, which every local user can list.
LOGTO_USER_PASSWORD=$password python3 "$admin" set-password "$email" > /dev/null || exit $((10 + $?))
printf '%s' "$password" | gh secret set E2E_LIVE_LOGTO_PASSWORD --repo "$repo" > /dev/null || exit 20
echo "rotated: Logto holds a new verified password and E2E_LIVE_LOGTO_PASSWORD carries the same value"
