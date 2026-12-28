# Sandbox sync (nightly)

The **Nightly sandbox sync** workflow (`.github/workflows/nightly-sandbox.yml`) runs each provider's
sync end to end on GitHub's hosted runners, never on the production host and never against a real
account. It starts a throwaway Postgres and the API, connects the provider, lets the connect's first
sync run, and fails when the sync errors, the API logs at Error or Fatal, or no account or no
transaction arrives. A failing run keeps the scrubbed API log as the `sandbox-log-<provider>` artifact.

| Provider | Source of replies | Status |
| --- | --- | --- |
| Monobank | recorded replies (`tests/sandbox/replies/monobank/`), served by `scripts/sandbox/replay_server.py`; Monobank has no sandbox | wired |
| TrueLayer | TrueLayer sandbox mock bank | not wired: needs the sandbox application keys and a scripted consent page at the mock bank |
| Enable Banking | Enable Banking sandbox application | not wired: needs the sandbox application id and key, a scripted consent page, and a key check in the guard |
| Binance | Spot testnet | not wired: needs testnet API keys |
| Interactive Brokers | paper account if Flex downloads unattended, else recorded replies | not wired |

## Reproduce one provider locally

```bash
scripts/sandbox-sync.sh monobank
```

Needs dotnet 10, Docker and Python 3. It rebuilds the API on every run, so a fix to backend code is what the sync runs. It prints `PASSED` with the counts, or `FAILED` with each
reason and the path of the scrubbed log (`sandbox-logs/<provider>.log`). Provider keys are read from the
environment under the API's own configuration names (`Binance__BaseUrl`, `TrueLayer__ClientId`, ...).

## Address guard

`scripts/sandbox/guard.py` runs before the API starts. It is an allowlist: every address the provider
uses must be a loopback address or a named sandbox host, and an unset address is refused because most
providers (Monobank, Binance, IBKR, Enable Banking) default to their production host. Enable Banking's sandbox and production share one host
and differ by the application key, so the guard refuses Enable Banking until a sandbox-key check exists.

## Failure drill

Dispatch the workflow with `wrong_address` checked: Monobank points at a closed local port, the sync
fails, the run is red and its log names the failing call.
