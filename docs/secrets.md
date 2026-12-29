# Secrets

Infinitary Secrets on lifekit-vps holds every value of `docker/.env.sops`. The file is a copy,
written through approved runs and read by `docker/deploy.sh` to build `docker/.env` at deploy time.
The stack repository (lifekit-stack) uses the same store for its two files; its
`docs/secrets-runbook.md` describes the shared mechanics (approvals, the exit-code table).

## Where each value lives

- The 29 non-empty names this repository does not share with the stack are kept under the place
  `finance-sentry` (`GOCARDLESS_SECRET_ID` and `GOCARDLESS_SECRET_KEY` are empty in the file, so
  nothing is kept for them) (`infinitary-secrets-axi list` shows each reference). Three of them are
  unread leftovers that can be dropped from the file: `GRAFANA_ADMIN_PASSWORD` and
  `GRAFANA_ROOT_URL` (lifekit-stack owns Grafana now) and `MCP_TOKEN` (no compose file or code
  here has read it since the static MCP token gave way to OAuth). No tracked file reads
  `DOCKER_GID` either.
- Four error tracker DSNs (`API_ERRORS_DSN`, `MCP_ERRORS_DSN`, `GATEWAY_ERRORS_DSN`, `FRONTEND_ERRORS_DSN`),
  one per tracker project, are kept under the place `finance-sentry` (references
  `finance-sentry-<service>-errors-dsn`). A DSN only authorizes sending events to its project. The first
  three go to the services over the container network; the frontend's is the tracker's tailnet ingest, read by
  the browser (public to the pages that load it by nature). On exposure, recreate the project with
  lifekit-stack's `scripts/errors/add-project.sh`, keep the new DSN and publish it as above. Blank = off.
- Four values are held by both repositories. They are kept once, under the stack's reference, and
  written to both files:

| This file | Stack's name | Reference |
| --- | --- | --- |
| `OPENCLAW_GATEWAY_TOKEN` | `OPENCLAW_GATEWAY_TOKEN` | `openclaw-gateway-token` |
| `COMPANION_AGENT_TRIGGER_TOKEN` | `OPENCLAW_HOOK_TOKEN` | `openclaw-hook-token` |
| `BACKUP_R2_ACCESS_KEY` | `OFFBOX_BACKUP_R2_ACCESS_KEY_ID` | `offbox-backup-r2-access-key-id` |
| `BACKUP_R2_SECRET_KEY` | `OFFBOX_BACKUP_R2_SECRET_ACCESS_KEY` | `offbox-backup-r2-secret-access-key` |

Rotating one of the four is one change in the store and one publish in each repository.

## Replacing a value

The owner types the new value once, on Infinitary's own card; the crew never sees it.

1. `infinitary-secrets-axi ask --replace <reference> --reason '<why>' --id <id>` (a value the crew
   can generate comes from `bring` with `"source":{"run":["/usr/bin/openssl","rand","-hex","32"]}`,
   `"reads":"value"`, `"trim":"newline"` and `"replace":"<reference>"`).
2. Publish in one approved run **from a lifekit-stack checkout**, which holds the one copy of the
   publish script (`scripts/set-secret.sh`, its `--repo` flag points it at this checkout). The crew
   key is the reference `crew-age-key`:

   ```bash
   infinitary-secrets-axi inject \
     --env '{"SOPS_AGE_KEY":"crew-age-key","JWT_SECRET":"<reference>"}' \
     --reason 'Write the new JWT secret into finance-sentry docker/.env.sops' --id <id> \
     -- bash scripts/set-secret.sh --publish --repo <finance-sentry checkout> JWT_SECRET
   ```

   For a shared value, give this file's name and the stack's reference
   (`"COMPANION_AGENT_TRIGGER_TOKEN":"openclaw-hook-token"`). `--add` appends a name the file does
   not hold yet. `--check` compares without writing. The exit-code table is the stack's
   (`docs/secrets-runbook.md` in lifekit-stack): an approved run's output never reaches the crew,
   so the exit code is the answer.
3. Commit the encrypted file, open the pull request, merge it once CI is green. The next deploy
   picks it up.

The file keeps three recipients (`.sops.yaml`): the owner's key, the crew key and the deploy key.
Publishing never changes them, and CI's `check-sops-recipients.sh` fails when they and the file
disagree.

## The deploy key

The deploy runs on a self-hosted runner, not in an approved run, so it reads a key file:
`~/.config/sops/age/finance-sentry.agekey` on the runner's account (`docker/deploy.sh`,
`docker/secrets-decrypt.sh`, `docker/secrets-edit.sh` default to it; `SOPS_AGE_KEY_FILE` overrides
it). It holds a key made for this one job: a recipient of `docker/.env.sops` alone, so it opens no
file of the stack's. The key itself is kept in Infinitary Secrets as
`finance-sentry-deploy-age-key`; the file is a copy written by an approved run, mode 0600. The
owner's key file is not read by anything in this repository.

Rotating it takes two merges, so the deploy that each merge starts can still open the file:

1. Bring a new key into Secrets (a `bring` whose source runs
   `bash -c "age-keygen 2>/dev/null | grep '^AGE-SECRET-KEY-1'"`, `"reads":"value"`,
   `"trim":"newline"` and `"replace":"finance-sentry-deploy-age-key"`: the one name stays). The old
   private half is then gone from Secrets, but the key file on the host still holds it, so the
   deploy of this merge can open the file.
   Read its public half into a fresh file with an approved run
   (`bash -c 'printf %s "$KEY" | age-keygen -y > <fresh path>'`). Add it to `.sops.yaml` **beside**
   the old deploy recipient, re-key `docker/.env.sops` in an approved run with the crew key (the
   `.sops.yaml` header has the command), and merge. That merge's deploy still opens the file with
   the old key file.
2. Write the new key into `~/.config/sops/age/finance-sentry.agekey` with an approved run, check
   that `docker/secrets-decrypt.sh` opens the file with it, then remove the old recipient in a
   second change and re-key again.

## Editing by hand

An operator who holds a key file edits in place with
`SOPS_AGE_KEY_FILE=<file> docker/secrets-edit.sh`. A value changed that way is brought into
Secrets under the same name afterwards, so the store stays the master.
