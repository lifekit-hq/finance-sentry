#!/usr/bin/env python3
"""Refuses a sandbox run whose provider address is not a sandbox, test or local one.

An allowlist, not a denylist: every address the API will call must be named here, so a production
host, a look-alike host and an address left at the API's production default all fail the same way.
Enable Banking is refused outright until it is wired: its sandbox and production share one host and
differ by the application key, which this check cannot see.
"""
import ipaddress
import os
import sys
from urllib.parse import urlsplit

# Configuration key (as the API reads it from the environment) -> hosts that are not production.
ALLOWED_HOSTS = {
    "Monobank__BaseUrl": set(),
    "TrueLayer__AuthBaseUrl": {"auth.truelayer-sandbox.com"},
    "TrueLayer__ApiBaseUrl": {"api.truelayer-sandbox.com"},
    "EnableBanking__ApiBaseUrl": set(),
    "Binance__BaseUrl": {"testnet.binance.vision"},
    "IbkrFlex__BaseUrl": set(),
    "IbkrOAuth__BaseUrl": set(),
}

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
    if key == "EnableBanking__ApiBaseUrl":
        return f"{key} points at {host}, its production host too; refused until a sandbox-key check exists"
    return f"{key} points at {host}, which is not a sandbox or test address"


def check(provider: str, env: dict[str, str]) -> list[str]:
    if provider not in PROVIDER_KEYS:
        return [f"unknown provider {provider}"]
    return [r for k in PROVIDER_KEYS[provider] if (r := check_address(k, env.get(k)))]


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
