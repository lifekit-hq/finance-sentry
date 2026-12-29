# Sandbox sync (nightly)

The **Nightly sandbox sync** workflow (`.github/workflows/nightly-sandbox.yml`) runs each provider's
sync end to end on GitHub's hosted runners, never on the production host and never against a real
account. It starts a throwaway Postgres and the API, connects the provider, lets the connect's first
sync run, and fails when the sync errors, the API logs at Error or Fatal, or no account, holding or
transaction arrives. Error and Fatal lines count from the API's start, not from the connect call: a healthy
start logs none, so one there is a fault that left the API up. A failing run keeps the scrubbed API log as
the `sandbox-log-<provider>` artifact.

| Provider | Source of replies | What a pass needs | Keys (repository secrets) | In the nightly |
| --- | --- | --- | --- | --- |
| Monobank | recorded replies (`tests/sandbox/replies/monobank/`); Monobank has no sandbox | accounts and transactions | none | yes |
| Interactive Brokers | recorded Flex replies (`tests/sandbox/replies/ibkr/`): IBKR paper accounts get no Flex Web Service token | holdings and trades | none | yes |
| TrueLayer | the sandbox Mock Bank (`uk-cs-mock`, test user `john` / `doe`), reached through its consent page in a headless browser | accounts and transactions | `SANDBOX_TRUELAYER_CLIENT_ID`, `SANDBOX_TRUELAYER_CLIENT_SECRET` | not yet: the sandbox application and its secrets do not exist yet |
| Enable Banking | the S-Pankki sandbox bank (Finland) of a SANDBOX application, signed in as the test user its `GET /aspsps` lists, through the consent page in a headless browser | its card account and transactions: Finance Sentry reads only the card from an Enable Banking consent | `SANDBOX_ENABLEBANKING_APPLICATION_ID`, `SANDBOX_ENABLEBANKING_PRIVATE_KEY_PEM` | yes |
| Binance | recorded Spot testnet replies (`tests/sandbox/replies/binance/`): the testnet refuses GitHub's hosted runners as a restricted location | holdings | none | yes |

A provider marked "not yet" has its connect, consent and judgement written in `scripts/sandbox/sync.py` but has
not run against its sandbox; it joins the workflow's matrix once its keys are repository secrets.

The replay providers run through `scripts/sandbox/replay_server.py`, which dates every recorded entry
relative to the day of the run. The IBKR replay answers the first poll of each statement with
"generation in progress" (code 1019), as IBKR does.

The Binance replay answers as the testnet does: it checks the key, the signature and the timestamp of each
signed read, answers a pair the testnet does not list with its "Invalid symbol" refusal, and serves no
`/sapi` path (a GET is not found, a POST is redirected to the home page). The API reads the funding wallet,
Earn and transfer history (`/sapi`) as optional sources and logs those refusals at Warning, which does not
fail a run.

The TrueLayer and Enable Banking sandbox applications register
`http://localhost:5001/api/v1/accounts/<provider>/callback` as their redirect address. Nothing listens
there: the consent script (`scripts/sandbox/consent/`, a pinned Playwright) reads the code and state off
the browser's request and the run finishes the connect through the API. The script opens the pages in
English (the banks otherwise answer in their own language) and ticks every account a consent page offers.

Enable Banking's own Mock ASPSP is not used: its consent page signs in to the Enable Banking control panel
as the person who owns the application, which an unattended run cannot do. The S-Pankki sandbox serves its
own test accounts with recent booked transactions, so nothing needs entering by hand.

## Reproduce one provider locally

```bash
scripts/sandbox-sync.sh monobank
```

Needs dotnet 10, Docker and Python 3; TrueLayer and Enable Banking also need Node 22 and the consent
browser (`npm ci --prefix scripts/sandbox/consent && npx --prefix scripts/sandbox/consent playwright install chromium`).
It rebuilds the API on every run, so a fix to backend code is what the sync runs. It prints `PASSED` with the counts, or `FAILED` with each
reason and the path of the scrubbed log (`sandbox-logs/<provider>.log`). Provider keys are read from the
environment under the API's own configuration names (`TrueLayer__ClientId`, `TrueLayer__ClientSecret`,
`EnableBanking__ApplicationId`, `EnableBanking__PrivateKeyPem`). Name them in `SCRUB_ENV` (comma separated) so the kept log and the printed
reasons are scrubbed of their values. A base address variable (`Binance__BaseUrl`, ...) left unset means the
provider's sandbox, or the recorded-reply server.

## Record the Binance replies again

The recordings hold the testnet account's balances, the prices that value them and each held pair's trade
history. Record them again when the API starts reading a new testnet call, or to see a change on Binance's side.
Run it from a machine the testnet serves (not GitHub's hosted runners), with a Spot testnet key
(testnet.binance.vision, Log In with GitHub, then Generate HMAC_SHA256 Key):

```bash
SANDBOX_BINANCE_API_KEY=... SANDBOX_BINANCE_API_SECRET=... \
    python3 scripts/sandbox/record_binance.py tests/sandbox/replies/binance
```

Every call it makes is a read, and its address is fixed to the testnet. It writes no key, signature or
account id.

## Address guard

`scripts/sandbox/guard.py` runs before the API starts. It is an allowlist: every address the provider
uses must be a loopback address or a named sandbox host, and an unset address is refused because most
providers (Monobank, Binance, IBKR, Enable Banking) default to their production host. Enable Banking's sandbox and production share one host
and differ by the application key, so the guard signs a request with the configured key and admits
`api.enablebanking.com` only when Enable Banking's `GET /application` reports that key's application as `SANDBOX`.

## Failure drill

Dispatch the workflow with `wrong_address` checked: every provider points at a closed local port, each
provider's sync fails, the run is red and each job's log names the failing call. IBKR's sync runs as a
background job, which the API retries and logs only at Warning, so its reason quotes the job's exception.
