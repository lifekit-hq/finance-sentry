#!/usr/bin/env python3
"""Records the Binance Spot testnet's replies to the reads a Finance Sentry sync makes, for the nightly replay.

The testnet refuses GitHub's hosted runners ("Service unavailable from a restricted location"), so the nightly
replays these recordings instead (scripts/sandbox/replay_server.py binance). Run it from a machine the testnet
serves, with a testnet key in the environment, and commit what it writes:

    SANDBOX_BINANCE_API_KEY=... SANDBOX_BINANCE_API_SECRET=... \
        python3 scripts/sandbox/record_binance.py tests/sandbox/replies/binance

Every call is a read. The address is fixed to the testnet, so a production key can never be read through it.
Nothing written names the key, its signature or the account's id.
"""
import hashlib
import hmac
import json
import os
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path
from urllib.parse import urlencode

TESTNET = "https://testnet.binance.vision"
# The quotes BinanceAdapter walks trades against, in its order; stablecoins themselves have no trade walk.
QUOTES = ["USDT", "USDC", "FDUSD", "BUSD"]
NO_TRADE_WALK = {"USDT", "USDC", "BUSD", "FDUSD", "DAI"}
# The API's request weight budget per minute on the testnet is 6000; stay well under it.
WEIGHT_CEILING = 4000
HOME_CHARS = 200


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args, **kwargs):
        return None


OPENER = urllib.request.build_opener(NoRedirect)


def call(method: str, path: str, params: dict | None = None, signed: bool = False) -> dict:
    """One testnet call: its status, content type, Location and body, never the request's URL."""
    key, secret = os.environ["SANDBOX_BINANCE_API_KEY"], os.environ["SANDBOX_BINANCE_API_SECRET"]
    query = urlencode(params or {})
    if signed:
        query = f"{query}&recvWindow=5000&timestamp={int(time.time() * 1000)}".lstrip("&")
        query += "&signature=" + hmac.new(secret.encode(), query.encode(), hashlib.sha256).hexdigest()
    req = urllib.request.Request(f"{TESTNET}{path}" + (f"?{query}" if query else ""), method=method)
    if signed:
        req.add_header("X-MBX-APIKEY", key)
    try:
        resp = OPENER.open(req, timeout=30)
    except urllib.error.HTTPError as e:
        resp = e
    with resp:
        body = resp.read().decode(errors="replace")
        used = int(resp.headers.get("X-MBX-USED-WEIGHT-1M") or 0)
        if used > WEIGHT_CEILING:
            time.sleep(61 - time.time() % 60)
        return {"status": resp.status, "contentType": resp.headers.get("Content-Type") or "",
                "location": resp.headers.get("Location") or "", "body": body}


def json_body(answer: dict, what: str):
    if answer["status"] != 200:
        sys.exit(f"{what} answered {answer['status']}: {answer['body'][:200]}")
    return json.loads(answer["body"])


def main() -> int:
    if len(sys.argv) != 2:
        sys.exit("usage: record_binance.py <replies folder>")
    out = Path(sys.argv[1])
    out.mkdir(parents=True, exist_ok=True)

    account = json_body(call("GET", "/api/v3/account", signed=True), "the account read")
    # The account's id identifies the key's owner; the API never reads it.
    account["uid"] = 0
    tickers = json_body(call("GET", "/api/v3/ticker/price"), "the price read")
    listed = {t["symbol"] for t in tickers}

    held = [b["asset"] for b in account["balances"] if float(b["free"]) + float(b["locked"]) > 0]
    trades = {}
    for asset in held:
        if asset in NO_TRADE_WALK:
            continue
        for quote in QUOTES:
            symbol = f"{asset}{quote}"
            if symbol in listed:
                trades[symbol] = json_body(call("GET", "/api/v3/myTrades", {"symbol": symbol, "limit": 1000},
                                                signed=True), f"the {symbol} trade read")

    # Holdings are valued at {asset}USDT, or at {asset}BTC times BTCUSDT (BinanceHoldingsAggregator).
    pricing = {"BTCUSDT"} | {f"{a}{q}" for a in held for q in ("USDT", "BTC")}
    unlisted = next((f"{a}{q}" for a in held if a not in NO_TRADE_WALK for q in QUOTES if f"{a}{q}" not in listed),
                    "NOSUCHPAIRUSDT")
    sapi_get = call("GET", "/sapi/v1/capital/deposit/hisrec", signed=True)
    sapi_post = call("POST", "/sapi/v1/asset/get-funding-asset", signed=True)
    home = call("GET", "/")
    refusals = {
        # What the testnet answers a pair it does not list (BinanceAdapter reads it as "no such pair").
        "unlistedSymbol": {k: v for k, v in call("GET", "/api/v3/myTrades", {"symbol": unlisted, "limit": 1000},
                                                  signed=True).items() if k != "location"},
        # The testnet serves no /sapi path: a GET is not found, a POST is sent to its home page.
        "sapiGet": {k: sapi_get[k] for k in ("status", "contentType", "body")},
        "sapiPost": {k: sapi_post[k] for k in ("status", "contentType", "location", "body")},
        # The API only learns the home page is not JSON; its opening is enough to show that.
        "home": {"status": home["status"], "contentType": home["contentType"], "body": home["body"][:HOME_CHARS]},
    }
    write_replies(out, account, [t for t in tickers if t["symbol"] in pricing], trades, refusals)
    print(f"recorded {len(held)} held assets, {len(trades)} trade pairs, "
          f"{sum(len(r) for r in trades.values())} fills into {out}")
    return 0


def write_replies(out: Path, account: dict, tickers: list, trades: dict, refusals: dict) -> None:
    """One balance, price or pair a line, so a fresh recording's diff shows what changed."""
    head = json.dumps({k: v for k, v in account.items() if k != "balances"}, indent=1)[:-2]
    (out / "account.json").write_text(head + ',\n "balances": [\n' + ",\n".join(
        "  " + json.dumps(b, ensure_ascii=False) for b in account["balances"]) + "\n ]\n}\n")
    (out / "ticker-price.json").write_text("[\n" + ",\n".join(json.dumps(t) for t in tickers) + "\n]\n")
    (out / "my-trades.json").write_text("{\n" + ",\n".join(
        f"{json.dumps(symbol)}: {json.dumps(trades[symbol])}" for symbol in sorted(trades)) + "\n}\n")
    (out / "refusals.json").write_text(json.dumps(refusals, indent=1) + "\n")


if __name__ == "__main__":
    sys.exit(main())
