#!/usr/bin/env python3
"""Runs one provider's sync end to end against its sandbox (or recorded replies) and judges it.

The same program runs in the nightly workflow and on a fix task's machine:
    scripts/sandbox-sync.sh <provider>

It starts a throwaway Postgres, the API, and, for a provider with
no sandbox, the recorded-reply server; signs in as the API's seeded smoke account with a token it
signs itself; connects the provider (through its consent page in a headless browser for a bank that
asks one); waits for the connect's first sync; then fails when the sync errored, the API logged at
Error or Fatal at any point from its start, or no account, holding or transaction arrived. The API log is
scrubbed and kept in SANDBOX_LOG_DIR (default: ./sandbox-logs).
"""
import argparse
import base64
import hashlib
import hmac
import json
import os
import secrets
import shutil
import signal
import socket
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request
from urllib.parse import urlsplit
import uuid
from dataclasses import dataclass
from pathlib import Path
from typing import Callable

sys.path.insert(0, str(Path(__file__).resolve().parent))
import guard  # noqa: E402
import scrub  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
SMOKE_EMAIL = "sandbox-nightly@example.test"
API = "http://127.0.0.1:{port}/api/v1"
REPLAY_TOKEN = "sandbox-replay-token-0001"
REPLAY_SECRET = "sandbox-replay-secret-0001"
SYNC_WAIT_SECONDS = 240
# PublicApiBaseUrl: the bank returns the browser to <this>/api/v1/accounts/<provider>/callback, the address
# registered on each sandbox application. Nothing listens there; the consent script reads the code off it.
CALLBACK_BASE = "http://localhost:5001"
CONSENT = ROOT / "scripts/sandbox/consent/consent.mjs"


class RunFailed(Exception):
    pass


def free_port() -> int:
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        return s.getsockname()[1]


def b64url(raw: bytes) -> str:
    return base64.urlsafe_b64encode(raw).rstrip(b"=").decode()


def mint_token(secret: str, user_id: str) -> str:
    """HS256 access token for the API's `app` audience, the shape AccessTokenValidationParameters accepts."""
    head = b64url(json.dumps({"alg": "HS256", "typ": "JWT"}).encode())
    body = b64url(json.dumps({"sub": user_id, "aud": "app", "exp": int(time.time()) + 3600}).encode())
    sig = hmac.new(secret.encode(), f"{head}.{body}".encode(), hashlib.sha256).digest()
    return f"{head}.{body}.{b64url(sig)}"


def http(method: str, url: str, token: str | None = None, body: dict | None = None):
    req = urllib.request.Request(url, method=method, data=json.dumps(body).encode() if body is not None else None)
    req.add_header("Content-Type", "application/json")
    if token:
        req.add_header("Authorization", f"Bearer {token}")
    try:
        with urllib.request.urlopen(req, timeout=30) as resp:
            return resp.status, _decode(resp.read())
    except urllib.error.HTTPError as e:
        return e.code, _decode(e.read())
    except (urllib.error.URLError, TimeoutError, ConnectionError) as e:
        raise RunFailed(f"{method} {urlsplit(url).path} did not answer: {type(e).__name__}: {e}") from e


def _decode(raw: bytes):
    """JSON when the body is JSON, else its first 300 characters: an API error page must not end the run."""
    if not raw:
        return None
    try:
        return json.loads(raw)
    except ValueError:
        return raw.decode(errors="replace")[:300]


def _events(log_path: Path, since: str):
    """The API's log events from `since` on (compact JSON log, one object a line)."""
    for line in log_path.read_text(errors="replace").splitlines():
        try:
            event = json.loads(line)
        except ValueError:
            continue
        if isinstance(event, dict) and event.get("@t", "") >= since:
            yield event


def error_lines(log_path: Path, since: str = "") -> list[str]:
    """Rendered messages of the API's Error and Fatal events from `since` on, or from its start without one."""
    return [f'{e.get("@l")}: {e.get("@m", e.get("@mt", ""))}'[:400]
            for e in _events(log_path, since) if e.get("@l") in ("Error", "Fatal")]


def job_failures(log_path: Path, since: str = "") -> list[str]:
    """First exception line of each background job attempt that threw from `since` on.

    A sync that runs as a Hangfire job (IBKR Flex) surfaces a failure only here: Hangfire catches the
    exception and logs the retry at Warning, so no Error event names the failing call.
    """
    found = []
    for e in _events(log_path, since):
        if e.get("SourceContext") == "Hangfire.AutomaticRetryAttribute":
            first = (e.get("@x") or e.get("@m") or "").splitlines()
            found.append((first[0] if first else "")[:400])
    return found


def judge_log(log_path: Path, connected_at: str, sync_problems: list[str]) -> list[str]:
    """The run's reasons to fail: the sync's own problems with what the API log adds to them.

    Error and Fatal events count from the API's start: a healthy start logs none, because the API writes its
    expected startup failures below Error, so one there is a fault that left the API up, such as a seed that
    failed while startup went on. Job failures count from `connected_at` and only explain a sync that failed.
    """
    problems = list(sync_problems)
    failed_jobs = job_failures(log_path, connected_at)
    if problems and failed_jobs:
        problems.append(f"the sync's background job failed {len(failed_jobs)} time(s); first: {failed_jobs[0]}")
    errors = error_lines(log_path)
    if errors:
        problems.insert(0, f"the API logged {len(errors)} Error or Fatal event(s); first: {errors[0]}")
    return problems


class Stack:
    """The processes of one run; everything stops and is removed when it closes."""

    def __init__(self, workdir: Path):
        self.workdir = workdir
        self.procs: list[subprocess.Popen] = []
        self.containers: list[str] = []

    def start_db(self) -> str:
        port, password = free_port(), secrets.token_hex(8)
        name = f"sandbox-pg-{uuid.uuid4().hex[:8]}"
        subprocess.run(["docker", "run", "-d", "--rm", "--name", name, "-p", f"127.0.0.1:{port}:5432",
                        "-e", "POSTGRES_USER=sandbox", "-e", f"POSTGRES_PASSWORD={password}",
                        "-e", "POSTGRES_DB=sandbox", "postgres:16-alpine"], check=True, capture_output=True)
        self.containers.append(name)
        for _ in range(60):
            if subprocess.run(["docker", "exec", name, "pg_isready", "-U", "sandbox"], capture_output=True).returncode == 0:
                break
            time.sleep(1)
        else:
            raise RunFailed("the throwaway Postgres did not become ready")
        self.db_exec = ["docker", "exec", "-i", name, "psql", "-U", "sandbox", "-d", "sandbox", "-tA"]
        return f"Host=127.0.0.1;Port={port};Database=sandbox;Username=sandbox;Password={password}"

    def psql(self, sql: str) -> str:
        return subprocess.run(self.db_exec, input=sql, capture_output=True, text=True, check=True).stdout.strip()

    def spawn(self, argv: list[str], env: dict, log: Path | None = None, capture_stdout: bool = False,
              cwd: Path = ROOT) -> subprocess.Popen:
        sink = open(log, "w") if log else subprocess.DEVNULL
        # A captured stdout is read once (the replay server's port), so the process's log goes to the sink: a
        # pipe nobody drains blocks the process once it fills.
        out, err = (subprocess.PIPE, sink) if capture_stdout else (sink, subprocess.STDOUT)
        p = subprocess.Popen(argv, env=env, cwd=cwd, stdout=out, stderr=err, start_new_session=True,
                             text=capture_stdout)
        self.procs.append(p)
        return p

    def close(self):
        for p in reversed(self.procs):
            if p.poll() is None:
                try:
                    os.killpg(p.pid, 15)
                    p.wait(timeout=20)
                except Exception:
                    os.killpg(p.pid, 9)
        for c in self.containers:
            subprocess.run(["docker", "rm", "-f", c], capture_output=True)


def _replay(stack: Stack, provider: str) -> str:
    signing = ["--secret", REPLAY_SECRET] if provider == "binance" else []
    log = Path(os.environ.get("SANDBOX_LOG_DIR", "sandbox-logs")).resolve() / f"{provider}-replay.log"
    p = stack.spawn([sys.executable, str(ROOT / "scripts/sandbox/replay_server.py"), provider,
                     "--token", REPLAY_TOKEN, *signing], dict(os.environ), log=log, capture_stdout=True)
    line = p.stdout.readline().strip()
    if not line.isdigit():
        raise RunFailed("the replay server did not start")
    return f"http://127.0.0.1:{line}"


def _required(*names: str) -> dict[str, str]:
    missing = [n for n in names if not os.environ.get(n)]
    if missing:
        raise RunFailed(f"{', '.join(missing)} not set: the sandbox account's keys come from the repository secrets "
                        "(see docs/sandbox-sync.md)")
    return {n: os.environ[n] for n in names}


def monobank_env(stack: Stack) -> dict[str, str]:
    return {"Monobank__BaseUrl": os.environ.get("Monobank__BaseUrl") or _replay(stack, "monobank")}


def ibkr_env(stack: Stack) -> dict[str, str]:
    return {"IbkrFlex__BaseUrl": os.environ.get("IbkrFlex__BaseUrl") or _replay(stack, "ibkr")}


def binance_env(stack: Stack) -> dict[str, str]:
    return {"Binance__BaseUrl": os.environ.get("Binance__BaseUrl") or _replay(stack, "binance")}


def truelayer_env(stack: Stack) -> dict[str, str]:
    return {
        **_required("TrueLayer__ClientId", "TrueLayer__ClientSecret"),
        "TrueLayer__AuthBaseUrl": os.environ.get("TrueLayer__AuthBaseUrl") or "https://auth.truelayer-sandbox.com",
        "TrueLayer__ApiBaseUrl": os.environ.get("TrueLayer__ApiBaseUrl") or "https://api.truelayer-sandbox.com",
        "PublicApiBaseUrl": CALLBACK_BASE,
    }


def enablebanking_env(stack: Stack) -> dict[str, str]:
    return {
        **_required("EnableBanking__ApplicationId", "EnableBanking__PrivateKeyPem"),
        "EnableBanking__ApiBaseUrl": os.environ.get("EnableBanking__ApiBaseUrl") or "https://api.enablebanking.com",
        # A sandbox bank whose published test user (GET /aspsps, sandbox.users) the consent walker signs in as.
        # Not the Mock ASPSP: its consent page signs in to the Enable Banking control panel, which no unattended
        # run can do.
        "EnableBanking__AspspName": "S-Pankki",
        "EnableBanking__AspspCountry": "FI",
        "PublicApiBaseUrl": CALLBACK_BASE,
    }


@dataclass
class Session:
    provider: str
    base: str
    token: str
    raw_log: Path
    stack: Stack
    user_id: str
    since: str = ""

    def call(self, method: str, path: str, body: dict | None, expect: int, what: str):
        status, answer = http(method, f"{self.base}{path}", self.token, body)
        if status != expect:
            cause = error_lines(self.raw_log, self.since)
            raise RunFailed(f"{what} answered {status}: {str(answer)[:200]}"
                            + (f"; the API logged: {cause[0]}" if cause else ""))
        return answer


def consent(session: Session, link: str) -> dict[str, str]:
    """Walks the bank's consent page in a headless browser; returns the code and state it hands back."""
    redirect = f"{CALLBACK_BASE}/api/v1/accounts/{session.provider}/callback"
    shot = Path(os.environ.get("SANDBOX_LOG_DIR", "sandbox-logs")).resolve() / f"{session.provider}-consent.png"
    try:
        done = subprocess.run(["node", str(CONSENT), session.provider, link, redirect, str(shot)],
                              capture_output=True, text=True, timeout=180)
    except subprocess.TimeoutExpired as e:
        raise RunFailed(f"the {session.provider} consent page did not finish in 180 s") from e
    if done.returncode != 0:
        last = (done.stderr.strip().splitlines() or ["no output"])[-1]
        raise RunFailed(f"the {session.provider} consent page failed: {last[:300]} (screenshot: {shot.name})")
    answer = json.loads(done.stdout)
    if answer.get("error"):
        raise RunFailed(f"the {session.provider} consent page returned error {answer['error']!r}")
    return answer


def connect_monobank(s: Session) -> None:
    s.call("POST", "/accounts/monobank/connect", {"Token": REPLAY_TOKEN}, 201, "connecting monobank")


def connect_ibkr(s: Session) -> None:
    s.call("POST", "/brokerage/ibkr/flex/connect", {"Token": REPLAY_TOKEN, "QueryId": "900001"}, 204,
           "connecting the IBKR Flex feed")


def connect_binance(s: Session) -> None:
    s.call("POST", "/crypto/binance/connect", {"ApiKey": REPLAY_TOKEN, "ApiSecret": REPLAY_SECRET}, 201,
           "connecting binance")


def connect_truelayer(s: Session) -> None:
    # The Mock Bank is picked from the API's own provider list, as a person picks a bank. Its id there is "mock":
    # the auth link's provider_id takes that id, and the "uk-cs-mock" form ends the auth dialog in an error.
    providers = s.call("GET", "/accounts/truelayer/providers?country=uk", None, 200, "listing the truelayer providers")
    mock = next((p for p in providers if p.get("displayName") == "Mock"), None)
    if mock is None:
        raise RunFailed(f"the truelayer provider list has no Mock bank: {[p.get('displayName') for p in providers]}")
    begun = s.call("POST", "/accounts/truelayer/connect",
                   {"ProviderId": mock["providerId"], "ProviderName": mock["displayName"]},
                   200, "starting the truelayer connect")
    back = consent(s, begun["link"])
    s.call("POST", "/accounts/truelayer/finalize", {"State": back["state"], "Code": back["code"]}, 200,
           "finishing the truelayer connect")


def connect_enablebanking(s: Session) -> None:
    begun = s.call("POST", "/accounts/enablebanking/connect", None, 200, "starting the enablebanking connect")
    back = consent(s, begun["link"])
    s.call("POST", "/accounts/enablebanking/finalize", {"State": back["state"], "Code": back["code"]}, 200,
           "finishing the enablebanking connect")


def judge_bank(s: Session) -> tuple[list[str], str]:
    accounts, txs = wait_for_sync(s.base, s.token, s.provider)
    problems = [f"account sync status is {a.get('syncStatus')!r}, not 'active'"
                for a in accounts if a.get("syncStatus") != "active"]
    if not accounts:
        problems.append("the sync brought no accounts")
    if txs == 0:
        problems.append("the sync brought no transactions")
    return problems, f"{len(accounts)} accounts, {txs} transactions"


def judge_binance(s: Session) -> tuple[list[str], str]:
    # The connect call runs the first sync before it answers, so one read sees its result.
    status, body = http("GET", f"{s.base}/crypto/holdings", s.token)
    holdings = [h for h in (body.get("holdings") or []) if h.get("provider") == "binance"] \
        if status == 200 and isinstance(body, dict) else []
    return ([] if holdings else ["the sync brought no holdings"]), f"{len(holdings)} holdings"


def judge_ibkr(s: Session) -> tuple[list[str], str]:
    deadline = time.time() + SYNC_WAIT_SECONDS
    positions: list[dict] = []
    while time.time() < deadline and not positions:
        status, body = http("GET", f"{s.base}/brokerage/holdings", s.token)
        positions = [p for p in (body.get("positions") or []) if p.get("provider") == "ibkr"] \
            if status == 200 and isinstance(body, dict) else []
        if not positions:
            time.sleep(3)
    trades = int(s.stack.psql('select count(*) from brokerage_sync."BrokerageTrades" '
                              f"where \"UserId\" = '{s.user_id}';") or 0)
    problems = [] if positions else ["the sync brought no holdings"]
    if trades == 0:
        problems.append("the sync brought no trades")
    return problems, f"{len(positions)} holdings, {trades} trades"


@dataclass(frozen=True)
class Provider:
    env: Callable[[Stack], dict[str, str]]
    connect: Callable[[Session], None]
    judge: Callable[[Session], tuple[list[str], str]]


PROVIDERS = {
    "monobank": Provider(monobank_env, connect_monobank, judge_bank),
    "truelayer": Provider(truelayer_env, connect_truelayer, judge_bank),
    "enablebanking": Provider(enablebanking_env, connect_enablebanking, judge_bank),
    "binance": Provider(binance_env, connect_binance, judge_binance),
    "ibkr": Provider(ibkr_env, connect_ibkr, judge_ibkr),
}


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("provider")
    args = ap.parse_args()
    # The API and replay server run in their own sessions, so a group kill misses them: turn the
    # signals a cancelled job sends into an exit that runs the cleanup in the finally block below.
    for sig in (signal.SIGTERM, signal.SIGHUP):
        signal.signal(sig, lambda signum, _frame: sys.exit(128 + signum))
    log_dir = Path(os.environ.get("SANDBOX_LOG_DIR", "sandbox-logs")).resolve()
    log_dir.mkdir(parents=True, exist_ok=True)
    work = Path(tempfile.mkdtemp(prefix="sandbox-run-"))
    raw_log = work / "api.log"
    stack = Stack(work)
    problems: list[str] = []
    summary = ""
    try:
        summary = run(args.provider, stack, raw_log)
    except RunFailed as e:
        problems.extend(e.args[0] if isinstance(e.args[0], list) else [str(e)])
    except subprocess.CalledProcessError as e:
        problems.append(f"a setup command failed: {e.cmd[0]} exited {e.returncode}")
    finally:
        stack.close()
        keep = log_dir / f"{args.provider}.log"
        names = [n for n in os.environ.get("SCRUB_ENV", "").split(",") if n]
        secret_values = [os.environ[n] for n in names if os.environ.get(n)]
        if raw_log.exists():
            keep.write_text(scrub.scrub(raw_log.read_text(errors="replace"), secret_values))
        shutil.rmtree(work, ignore_errors=True)
    if problems:
        print(f"FAILED {args.provider} sandbox sync:", file=sys.stderr)
        for p in problems:
            print(f"  - {scrub.scrub(p, secret_values)}", file=sys.stderr)
        print(f"  scrubbed API log: {log_dir / (args.provider + '.log')}", file=sys.stderr)
        return 1
    print(f"PASSED {args.provider} sandbox sync: {summary}")
    return 0


def run(provider: str, stack: Stack, raw_log: Path) -> str:
    if provider not in PROVIDERS or provider not in guard.PROVIDER_KEYS:
        raise RunFailed(f"unknown provider {provider}; known: {', '.join(PROVIDERS)}")
    spec = PROVIDERS[provider]
    dsn = stack.start_db()
    penv = spec.env(stack)
    refusal = guard.check(provider, {**os.environ, **penv})
    if refusal:
        raise RunFailed("refused to start: " + "; ".join(refusal))

    port = free_port()
    jwt_secret = secrets.token_hex(32)
    # The workflow sets every provider's variables and leaves the ones a job does not use empty; the API would
    # read an empty one as a value (an empty address fails its startup checks), so an empty one is unset.
    env = {k: v for k, v in os.environ.items() if v or "__" not in k}
    env.update({
        "ASPNETCORE_URLS": f"http://127.0.0.1:{port}",
        "ASPNETCORE_ENVIRONMENT": "Production",
        "ConnectionStrings__Default": dsn,
        "Jwt__Secret": jwt_secret,
        "Encryption__Keys__1": base64.b64encode(secrets.token_bytes(32)).decode(),
        "Encryption__CurrentKeyVersion": "1",
        "Auth__SmokeAccount__Email": SMOKE_EMAIL,
        **penv,
    })
    api_dll = ROOT / "backend/src/FinanceSentry.API/bin/Release/net10.0/FinanceSentry.API.dll"
    # Incremental: a fix task that edited backend code must never rerun a stale build.
    subprocess.run(["dotnet", "build", "backend/src/FinanceSentry.API", "-c", "Release", "-v", "q"],
                   cwd=ROOT, check=True)
    # The content root is the project folder: appsettings.json is read from there.
    api = stack.spawn(["dotnet", str(api_dll)], env, log=raw_log, cwd=api_dll.parents[3])
    base = API.format(port=port)
    deadline = time.time() + 300
    while time.time() < deadline:
        if api.poll() is not None:
            raise RunFailed(f"the API exited with code {api.returncode} before it became ready")
        try:
            if http("GET", f"{base}/health/ready")[0] == 200:
                break
        except RunFailed:
            pass
        time.sleep(2)
    else:
        raise RunFailed("the API did not become ready in 300 s")

    user_id = stack.psql(f"select \"Id\" from auth.\"AspNetUsers\" where \"Email\" = '{SMOKE_EMAIL}';")
    if not user_id:
        raise RunFailed("the API did not seed its smoke account")
    session = Session(provider, base, mint_token(jwt_secret, user_id), raw_log, stack, user_id,
                      since=time.strftime("%Y-%m-%dT%H:%M:%S", time.gmtime()))
    spec.connect(session)
    problems, summary = spec.judge(session)
    problems = judge_log(raw_log, session.since, problems)
    if problems:
        raise RunFailed(problems)
    return f"{summary}, 0 Error events"


def wait_for_sync(base: str, token: str, provider: str) -> tuple[list[dict], int]:
    """Waits for the provider's accounts to leave pending/syncing; counts only that provider's rows.

    The API seeds the smoke account with a fake account and transactions of its own, which must not
    count as the provider's sync result.
    """
    deadline = time.time() + SYNC_WAIT_SECONDS
    accounts: list[dict] = []
    txs = 0
    while time.time() < deadline:
        status, body = http("GET", f"{base}/accounts", token)
        accounts = [a for a in (body.get("accounts") or []) if a.get("provider") == provider] \
            if status == 200 and isinstance(body, dict) else []
        if accounts and all(a.get("syncStatus") not in ("pending", "syncing") for a in accounts):
            ids = "&".join(f"accountId={a['accountId']}" for a in accounts)
            status, tb = http("GET", f"{base}/accounts/transactions?limit=1&{ids}", token)
            txs = (tb or {}).get("totalCount", 0) if status == 200 and isinstance(tb, dict) else 0
            if txs or all(a.get("syncStatus") in ("active", "failed", "reauth_required") for a in accounts):
                break
        time.sleep(3)
    return accounts, txs


if __name__ == "__main__":
    sys.exit(main())
