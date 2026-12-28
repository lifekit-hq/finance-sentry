#!/usr/bin/env python3
"""Serves recorded provider replies for providers that have no sandbox (Monobank).

Fixtures sit in tests/sandbox/replies/<provider>/. A statement entry carries `daysAgo` instead of a
time: the server turns it into a time relative to now, so the API's rolling 90-day window always
contains the entries. Requests with the wrong token get the 403 the real provider gives.
"""
import argparse
import json
import re
import sys
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2] / "tests" / "sandbox" / "replies"
STATEMENT = re.compile(r"^/personal/statement/([^/]+)/(\d+)/(\d+)$")


def statement_entries(provider_dir: Path, from_ts: int, to_ts: int, now: int) -> list[dict]:
    entries = []
    for raw in json.loads((provider_dir / "statement.json").read_text()):
        entry = {k: v for k, v in raw.items() if k != "daysAgo"}
        entry["time"] = now - int(raw["daysAgo"]) * 86400
        if from_ts <= entry["time"] <= to_ts:
            entries.append(entry)
    return entries


def make_handler(token: str, provider_dir: Path):
    class Handler(BaseHTTPRequestHandler):
        def _send(self, status: int, body) -> None:
            data = json.dumps(body).encode()
            self.send_response(status)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)

        def do_GET(self):  # noqa: N802
            if self.headers.get("X-Token") != token:
                return self._send(403, {"errorDescription": "Unknown 'X-Token'"})
            if self.path == "/personal/client-info":
                return self._send(200, json.loads((provider_dir / "client-info.json").read_text()))
            m = STATEMENT.match(self.path)
            if m:
                return self._send(200, statement_entries(provider_dir, int(m[2]), int(m[3]), int(time.time())))
            self._send(404, {"errorDescription": "No recorded reply for this path"})

        def log_message(self, fmt, *args):
            sys.stderr.write("replay: " + fmt % args + "\n")

    return Handler


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("provider", choices=["monobank"])
    ap.add_argument("--token", required=True)
    ap.add_argument("--port", type=int, default=0)
    args = ap.parse_args()
    server = ThreadingHTTPServer(("127.0.0.1", args.port), make_handler(args.token, ROOT / args.provider))
    print(server.server_address[1], flush=True)
    server.serve_forever()
    return 0


if __name__ == "__main__":
    sys.exit(main())
