#!/usr/bin/env python3
"""Removes secrets and account identifiers from a log before it is kept as an artifact.

Reads stdin, writes stdout. Exact secret values come from the environment variable names listed in
SCRUB_ENV (comma separated) and are replaced first; patterns catch what the run could not name.
"""
import os
import re
import sys

PATTERNS = [
    (re.compile(r"-----BEGIN [A-Z ]*PRIVATE KEY-----.*?-----END [A-Z ]*PRIVATE KEY-----", re.S), "[key]"),
    (re.compile(r"-----BEGIN [A-Z ]*PRIVATE KEY-----[^\"]*"), "[key]"),
    (re.compile(r"(?i)\bbearer\s+[A-Za-z0-9._~+/=-]{8,}"), "Bearer [token]"),
    (re.compile(r"\beyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]*"), "[jwt]"),
    (re.compile(r"(?i)(x-token|x-mbx-apikey|api[-_]?key|secret|token|password|passwd|authorization)(\\?[\"']?\s*[:=]\s*\\?[\"']?)[^\s\"'&,;}]{4,}"), r"\1\2[value]"),
    (re.compile(r"\b[A-Z]{2}\d{2}[A-Z0-9]{11,30}\b"), "[iban]"),
    (re.compile(r"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}"), "[email]"),
    # A key-like run: mixed case and a digit, delimited so URL path segments and migration ids stay.
    (re.compile(r"(?<![A-Za-z0-9/_.:-])(?=[A-Za-z0-9+/]*\d)(?=[A-Za-z0-9+/]*[a-z])(?=[A-Za-z0-9+/]*[A-Z])"
                r"[A-Za-z0-9+/]{40,}={0,2}(?![A-Za-z0-9/_.:-])"), "[blob]"),
]


def scrub(text: str, secrets: list[str] | None = None) -> str:
    for s in sorted((s for s in (secrets or []) if len(s) >= 4), key=len, reverse=True):
        text = text.replace(s, "[secret]")
    for pattern, repl in PATTERNS:
        text = pattern.sub(repl, text)
    return text


def main() -> int:
    names = [n for n in os.environ.get("SCRUB_ENV", "").split(",") if n]
    secrets = [os.environ[n] for n in names if os.environ.get(n)]
    sys.stdout.write(scrub(sys.stdin.read(), secrets))
    return 0


if __name__ == "__main__":
    sys.exit(main())
