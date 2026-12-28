#!/usr/bin/env python3
"""Runs one provider's sync end to end against its sandbox (or recorded replies) and judges it.

The same program runs in the nightly workflow and on a fix task's machine:
    scripts/sandbox-sync.sh <provider>

It starts a throwaway Postgres, the API, and, for a provider with
no sandbox, the recorded-reply server; signs in as the API's seeded smoke account with a token it
signs itself; connects the provider; waits for the connect's first sync; then fails when the sync
errored, the API logged at Error or Fatal, or no account or no transaction arrived. The API log is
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
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import guard  # noqa: E402
import scrub  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
SMOKE_EMAIL = "sandbox-nightly@example.test"
API = "http://127.0.0.1:{port}/api/v1"
REPLAY_TOKEN = "sandbox-replay-token-0001"
SYNC_WAIT_SECONDS = 240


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


def error_lines(log_path: Path, since: str = "") -> list[str]:
    """Rendered messages of the API's Error and Fatal events from `since` on (compact JSON log, one object a line).

    Counting starts at the connect call: on a fresh database the API's startup logs its migration-history
    probe at Error before the first table exists, which is not a sync fault.
    """
    found = []
    for line in log_path.read_text(errors="replace").splitlines():
        try:
            event = json.loads(line)
        except ValueError:
            continue
        if isinstance(event, dict) and event.get("@l") in ("Error", "Fatal") and event.get("@t", "") >= since:
            found.append(f'{event.get("@l")}: {event.get("@m", event.get("@mt", ""))}'[:400])
    return found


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
        out = subprocess.PIPE if capture_stdout else (open(log, "w") if log else subprocess.DEVNULL)
        p = subprocess.Popen(argv, env=env, cwd=cwd, stdout=out, stderr=subprocess.STDOUT, start_new_session=True,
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


def provider_env(provider: str, stack: Stack) -> dict[str, str]:
    """Provider configuration for the API process; starts the replay server for a provider with no sandbox."""
    if provider != "monobank":
        raise RunFailed(f"provider {provider} is not wired into the sandbox run yet")
    if os.environ.get("Monobank__BaseUrl"):
        return {"Monobank__BaseUrl": os.environ["Monobank__BaseUrl"]}
    p = stack.spawn([sys.executable, str(ROOT / "scripts/sandbox/replay_server.py"), "monobank",
                     "--token", REPLAY_TOKEN], dict(os.environ), capture_stdout=True)
    line = p.stdout.readline().strip()
    if not line.isdigit():
        raise RunFailed("the replay server did not start")
    return {"Monobank__BaseUrl": f"http://127.0.0.1:{line}"}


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
        if raw_log.exists():
            names = [n for n in os.environ.get("SCRUB_ENV", "").split(",") if n]
            keep.write_text(scrub.scrub(raw_log.read_text(errors="replace"),
                                        [os.environ[n] for n in names if os.environ.get(n)]))
        shutil.rmtree(work, ignore_errors=True)
    if problems:
        print(f"FAILED {args.provider} sandbox sync:", file=sys.stderr)
        for p in problems:
            print(f"  - {scrub.scrub(p)}", file=sys.stderr)
        print(f"  scrubbed API log: {log_dir / (args.provider + '.log')}", file=sys.stderr)
        return 1
    print(f"PASSED {args.provider} sandbox sync: {summary}")
    return 0


def run(provider: str, stack: Stack, raw_log: Path) -> str:
    if provider not in guard.PROVIDER_KEYS:
        raise RunFailed(f"unknown provider {provider}")
    dsn = stack.start_db()
    penv = provider_env(provider, stack)
    refusal = guard.check(provider, penv)
    if refusal:
        raise RunFailed("refused to start: " + "; ".join(refusal))

    port = free_port()
    jwt_secret = secrets.token_hex(32)
    env = dict(os.environ)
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
    token = mint_token(jwt_secret, user_id)

    connected_at = time.strftime("%Y-%m-%dT%H:%M:%S", time.gmtime())
    status, body = http("POST", f"{base}/accounts/monobank/connect", token, {"Token": REPLAY_TOKEN})
    if status != 201:
        cause = error_lines(raw_log, connected_at)
        raise RunFailed(f"connecting {provider} answered {status}: {str(body)[:200]}"
                        + (f"; the API logged: {cause[0]}" if cause else ""))

    accounts, txs = wait_for_sync(base, token, provider)
    problems: list[str] = []
    errors = error_lines(raw_log, connected_at)
    if errors:
        problems.append(f"the API logged {len(errors)} Error or Fatal event(s); first: {errors[0]}")
    for a in accounts:
        if a.get("syncStatus") != "active":
            problems.append(f"account sync status is {a.get('syncStatus')!r}, not 'active'")
    if not accounts:
        problems.append("the sync brought no accounts")
    if txs == 0:
        problems.append("the sync brought no transactions")
    if problems:
        raise RunFailed(problems)
    return f"{len(accounts)} accounts, {txs} transactions, 0 Error events"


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
