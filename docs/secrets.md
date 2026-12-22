# Secrets

Infinitary Secrets on lifekit-vps holds every value of `docker/.env.sops`. The file is a copy,
written through approved runs and read by `docker/deploy.sh` to build `docker/.env` at deploy time.
The stack repository (lifekit-stack) uses the same store for its two files; its
`docs/secrets-runbook.md` describes the shared mechanics (approvals, the exit-code table).

## Where each value lives

- The 31 names this repository does not share with the stack are kept under the place
  `finance-sentry` (`infinitary-secrets-axi list` shows each reference). Three of them are
  unread leftovers that can be dropped from the file: `GRAFANA_ADMIN_PASSWORD` and
  `GRAFANA_ROOT_URL` (lifekit-stack owns Grafana now) and `MCP_TOKEN` (no compose file or code
  here has read it since the static MCP token gave way to OAuth). No tracked file reads
  `DOCKER_GID` either.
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
2. From the root of a clean checkout on a new branch, publish in one approved run. The crew key is
   the reference `crew-age-key`:

   ```bash
   infinitary-secrets-axi inject \
     --env '{"SOPS_AGE_KEY":"crew-age-key","JWT_SECRET":"<reference>"}' \
     --reason 'Write the new JWT secret into docker/.env.sops' --id <id> \
     -- bash docker/set-secret.sh --publish JWT_SECRET
   ```

   For a shared value, give this file's name and the stack's reference
   (`"COMPANION_AGENT_TRIGGER_TOKEN":"openclaw-hook-token"`). `--add` appends a name the file does not hold yet.
3. Commit the encrypted file, open the pull request, merge it once CI is green. The next deploy
   picks it up.

`docker/set-secret.sh --check [--names-to <fresh path>] <NAME>...` compares without writing.
The run's output never reaches the crew, so the exit code is the answer:

| Exit | Meaning |
| --- | --- |
| 0 | written (`--check`: every named value equals the file) |
| 2 | usage |
| 10 | no `SOPS_AGE_KEY` in the run |
| 11 | a named value is unset or empty |
| 12 | a value has a line break |
| 13 | a name is not in the file (a new secret: `--add`) |
| 14 | the key in `SOPS_AGE_KEY` does not open the file |
| 15 | the re-encrypted file failed its read-back; nothing was written |
| 16 | no `docker/.env.sops` in the working folder |
| 17 | `sops` is not installed |
| 18 | `--names-to` path already exists |
| 20 | `--check`: a value differs |

The file keeps its two recipients (`.sops.yaml`): the owner's key and the crew key. Publishing
never changes them, and CI's `check-sops-recipients.sh` fails when they and the file disagree.

## The deploy key

The deploy runs on a self-hosted runner, not in an approved run, so it reads a key file:
`~/.config/sops/age/finance-sentry.agekey` on the runner's account (`docker/deploy.sh`,
`docker/secrets-decrypt.sh`, `docker/secrets-edit.sh` all default to it; `SOPS_AGE_KEY_FILE`
overrides it). It holds the crew key, mode 0600, and is the one copy the host keeps of it. The
owner's own key file is not read by anything in this repository.

Placing or replacing the file is an approved run that writes it from `crew-age-key`.
Rotating the crew key means re-keying `docker/.env.sops` (the `.sops.yaml` header has the
command) and replacing that file.

## Editing by hand

An operator who holds a key file edits in place with
`SOPS_AGE_KEY_FILE=<file> docker/secrets-edit.sh`. A value changed that way is brought into
Secrets under the same name afterwards, so the store stays the master.
