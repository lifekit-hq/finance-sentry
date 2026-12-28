#!/usr/bin/env python3
"""Refuses a sandbox run whose provider address is not a sandbox, test or local one.

An allowlist, not a denylist: every address the API will call must be named here, so a production
host, a look-alike host and an address left at the API's production default all fail the same way.
Enable Banking's sandbox and production share one host and differ by the application key, so that
host passes only when Enable Banking itself says the configured key belongs to a SANDBOX application.
"""
import base64
import ipaddress
import json
import os
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request
from typing import Callable
from urllib.parse import urlsplit

# Configuration key (as the API reads it from the environment) -> hosts that are not production.
ALLOWED_HOSTS = {
    "Monobank__BaseUrl": set(),
    "TrueLayer__AuthBaseUrl": {"auth.truelayer-sandbox.com"},
    "TrueLayer__ApiBaseUrl": {"api.truelayer-sandbox.com"},
    "EnableBanking__ApiBaseUrl": set(),  # api.enablebanking.com passes only through the key check below
    "Binance__BaseUrl": {"testnet.binance.vision"},
    "IbkrFlex__BaseUrl": set(),
    "IbkrOAuth__BaseUrl": set(),
}

# Hosts shared by sandbox and production, admitted only when the application key is a sandbox one.
KEY_CHECKED_HOSTS = {"EnableBanking__ApiBaseUrl": {"api.enablebanking.com"}}

# Keys each provider's run sets. A key left unset is refused too: most providers (Monobank, Binance,
# IBKR, Enable Banking) default to their production host, so an unset key could reach production.
PROVIDER_KEYS = {
    "monobank": ["Monobank__BaseUrl"],
    "truelayer": ["TrueLayer__AuthBaseUrl", "TrueLayer__ApiBaseUrl"],
    "enablebanking": ["EnableBanking__ApiBaseUrl"],
    "binance": ["Binance__BaseUrl"],
    "ibkr": ["IbkrFlex__BaseUrl"],
}


def _is_local(host: str) -> bool:
    if host == "localhost":
        return True
    try:
        return ipaddress.ip_address(host).is_loopback
    except ValueError:
        return False


def check_address(key: str, value: str | None) -> str | None:
    """Returns why the address is refused, or None when it may be used."""
    if not value:
        return f"{key} is not set, so the API may call its default, which is production for most providers"
    parts = urlsplit(value)
    if parts.scheme not in ("http", "https") or parts.hostname is None:
        return f"{key} is not an http(s) address"
    if parts.username is not None or parts.password is not None:
        return f"{key} carries user information"
    host = parts.hostname  # urlsplit lowercases it
    if _is_local(host):
        return None
    if parts.scheme != "https":
        return f"{key} uses plain http for the non-local host {host}"
    if host in ALLOWED_HOSTS.get(key, set()):
        return None
    return f"{key} points at {host}, which is not a sandbox or test address"


def _b64url(raw: bytes) -> str:
    return base64.urlsafe_b64encode(raw).rstrip(b"=").decode()


def _rs256(private_key_pem: str, data: bytes) -> bytes:
    fd, path = tempfile.mkstemp(suffix=".pem")  # created 0600; openssl reads the key only from a file
    try:
        with os.fdopen(fd, "w") as f:
            f.write(private_key_pem)
        return subprocess.run(["openssl", "dgst", "-sha256", "-sign", path], input=data,
                              capture_output=True, check=True).stdout
    finally:
        os.unlink(path)


def enable_banking_environment(api_base: str, application_id: str, private_key_pem: str) -> str:
    """The `environment` Enable Banking's GET /application reports for this key: SANDBOX or PRODUCTION.

    The JWT carries the claims the API's own client signs (EnableBankingHttpClient).
    """
    now = int(time.time())
    head = _b64url(json.dumps({"typ": "JWT", "alg": "RS256", "kid": application_id}).encode())
    body = _b64url(json.dumps({"iss": "enablebanking.com", "aud": "api.enablebanking.com",
                               "iat": now, "exp": now + 300}).encode())
    jwt = f"{head}.{body}.{_b64url(_rs256(private_key_pem, f'{head}.{body}'.encode()))}"
    req = urllib.request.Request(api_base.rstrip("/") + "/application", headers={"Authorization": f"Bearer {jwt}"})
    with urllib.request.urlopen(req, timeout=30) as resp:
        return str(json.loads(resp.read()).get("environment"))


def sandbox_key_refusal(env: dict[str, str], api_base: str,
                        environment_of: Callable[[str, str, str], str] = enable_banking_environment) -> str | None:
    """Why the Enable Banking key may not run against the shared host, or None when it is a sandbox key."""
    app_id, pem = env.get("EnableBanking__ApplicationId"), env.get("EnableBanking__PrivateKeyPem")
    if not app_id or not pem:
        return ("EnableBanking__ApplicationId and EnableBanking__PrivateKeyPem must be set: the host is shared with "
                "production, so only a key Enable Banking reports as SANDBOX may run")
    try:
        environment = environment_of(api_base, app_id, pem)
    except (urllib.error.URLError, TimeoutError, ConnectionError, ValueError, subprocess.CalledProcessError) as e:
        return f"could not ask Enable Banking which environment the key belongs to: {type(e).__name__}: {e}"
    if environment != "SANDBOX":
        return f"the Enable Banking key belongs to a {environment} application, not a SANDBOX one"
    return None


def check(provider: str, env: dict[str, str],
          environment_of: Callable[[str, str, str], str] = enable_banking_environment) -> list[str]:
    if provider not in PROVIDER_KEYS:
        return [f"unknown provider {provider}"]
    problems = []
    for key in PROVIDER_KEYS[provider]:
        value = env.get(key)
        parts = urlsplit(value or "")
        if parts.scheme == "https" and parts.username is None and parts.password is None \
                and parts.hostname in KEY_CHECKED_HOSTS.get(key, set()):
            refusal = sandbox_key_refusal(env, value, environment_of)
        else:
            refusal = check_address(key, value)
        if refusal:
            problems.append(refusal)
    return problems


def main(argv: list[str]) -> int:
    if len(argv) != 2:
        print("usage: guard.py <provider>  (addresses read from the environment)", file=sys.stderr)
        return 2
    problems = check(argv[1], dict(os.environ))
    for p in problems:
        print(f"refused: {p}", file=sys.stderr)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
