#!/usr/bin/env python3
"""Serves recorded provider replies for providers that have no usable sandbox (Monobank, IBKR Flex).

Fixtures sit in tests/sandbox/replies/<provider>/. Times are written relative to now, so the API's
rolling windows always contain them: a Monobank statement entry carries `daysAgo` instead of a time,
and the IBKR statement writes `{day-N}` for the UTC date N days ago. A request with the wrong token
gets the refusal the real provider gives.
"""
import argparse
import itertools
import json
import re
import sys
import time
from datetime import datetime, timedelta, timezone
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import parse_qs, urlsplit

ROOT = Path(__file__).resolve().parents[2] / "tests" / "sandbox" / "replies"
STATEMENT = re.compile(r"^/personal/statement/([^/]+)/(\d+)/(\d+)$")
DAY = re.compile(r"\{day-(\d+)\}")
IBKR_QUERY_ID = "900001"


def statement_entries(provider_dir: Path, from_ts: int, to_ts: int, now: int) -> list[dict]:
    entries = []
    for raw in json.loads((provider_dir / "statement.json").read_text()):
        entry = {k: v for k, v in raw.items() if k != "daysAgo"}
        entry["time"] = now - int(raw["daysAgo"]) * 86400
        if from_ts <= entry["time"] <= to_ts:
            entries.append(entry)
    return entries


def flex_statement(provider_dir: Path, today: datetime) -> str:
    """The recorded Flex statement with each {day-N} written as the yyyyMMdd date N days before `today`."""
    text = (provider_dir / "statement.xml").read_text()
    return DAY.sub(lambda m: (today - timedelta(days=int(m[1]))).strftime("%Y%m%d"), text)


def flex_ack(status: str, **fields: str) -> str:
    """A Flex Web Service SendRequest/GetStatement envelope, in the shape IBKR answers both with."""
    stamp = datetime.now(timezone.utc).strftime("%d %B, %Y %I:%M %p UTC")
    body = "".join(f"<{k}>{v}</{k}>" for k, v in fields.items())
    return f"<FlexStatementResponse timestamp='{stamp}'><Status>{status}</Status>{body}</FlexStatementResponse>"


def make_monobank_handler(token: str, provider_dir: Path):
    class Handler(_Base):
        def do_GET(self):  # noqa: N802
            if self.headers.get("X-Token") != token:
                return self._send(403, json.dumps({"errorDescription": "Unknown 'X-Token'"}), "application/json")
            if self.path == "/personal/client-info":
                return self._send(200, (provider_dir / "client-info.json").read_text(), "application/json")
            m = STATEMENT.match(self.path)
            if m:
                entries = statement_entries(provider_dir, int(m[2]), int(m[3]), int(time.time()))
                return self._send(200, json.dumps(entries), "application/json")
            self._send(404, json.dumps({"errorDescription": "No recorded reply for this path"}), "application/json")

    return Handler


def make_ibkr_handler(token: str, provider_dir: Path):
    references = itertools.count(4_100_000_001)
    polled: set[str] = set()

    class Handler(_Base):
        def do_GET(self):  # noqa: N802
            url = urlsplit(self.path)
            q = {k: v[0] for k, v in parse_qs(url.query).items()}
            if q.get("t") != token:
                return self._xml(flex_ack("Fail", ErrorCode="1015", ErrorMessage="Token is invalid."))
            if url.path == "/SendRequest":
                if q.get("q") != IBKR_QUERY_ID:
                    return self._xml(flex_ack("Fail", ErrorCode="1014", ErrorMessage="Query is invalid."))
                return self._xml(flex_ack("Success", ReferenceCode=str(next(references)),
                                          Url="https://ndcdyn.interactivebrokers.com/AccountManagement/FlexWebService/GetStatement"))
            if url.path == "/GetStatement":
                ref = q.get("q", "")
                # IBKR answers the first poll of a fresh reference with "generation in progress"; the API must poll on.
                if ref not in polled:
                    polled.add(ref)
                    return self._xml(flex_ack("Warn", ErrorCode="1019",
                                              ErrorMessage="Statement generation in progress. Please try again shortly."))
                return self._xml(flex_statement(provider_dir, datetime.now(timezone.utc)))
            self._xml(flex_ack("Fail", ErrorCode="1020", ErrorMessage="Invalid request or unable to validate request."))

        def _xml(self, body: str):
            self._send(200, body, "text/xml; charset=utf-8")

    return Handler


class _Base(BaseHTTPRequestHandler):
    def _send(self, status: int, body: str, content_type: str) -> None:
        data = body.encode()
        self.send_response(status)
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def log_message(self, fmt, *args):
        sys.stderr.write("replay: " + fmt % args + "\n")


HANDLERS = {"monobank": make_monobank_handler, "ibkr": make_ibkr_handler}


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("provider", choices=sorted(HANDLERS))
    ap.add_argument("--token", required=True)
    ap.add_argument("--port", type=int, default=0)
    args = ap.parse_args()
    handler = HANDLERS[args.provider](args.token, ROOT / args.provider)
    server = ThreadingHTTPServer(("127.0.0.1", args.port), handler)
    print(server.server_address[1], flush=True)
    server.serve_forever()
    return 0


if __name__ == "__main__":
    sys.exit(main())
