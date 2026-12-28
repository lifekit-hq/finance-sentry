"""Tests for the nightly sandbox run's guard, scrubber and replay server.

Intent: LIS-295 part fs-sandbox, "refuse to start the run with a production address" and "a failing run
keeps a scrubbed log". Run: python3 -m unittest discover -s tests/sandbox
"""
import json
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "sandbox"))
import guard  # noqa: E402
import replay_server  # noqa: E402
import scrub  # noqa: E402
import sync  # noqa: E402
import tempfile  # noqa: E402

PRODUCTION = {
    "Monobank__BaseUrl": "https://api.monobank.ua",
    "TrueLayer__AuthBaseUrl": "https://auth.truelayer.com",
    "TrueLayer__ApiBaseUrl": "https://api.truelayer.com",
    "Binance__BaseUrl": "https://api.binance.com",
    "IbkrFlex__BaseUrl": "https://ndcdyn.interactivebrokers.com/AccountManagement/FlexWebService",
    "EnableBanking__ApiBaseUrl": "https://api.enablebanking.com",
}


class GuardTests(unittest.TestCase):
    def test_production_addresses_are_refused(self):
        for key, url in PRODUCTION.items():
            provider = {"Monobank": "monobank", "TrueLayer": "truelayer", "Binance": "binance", "IbkrFlex": "ibkr", "EnableBanking": "enablebanking"}[key.split("__")[0]]
            env = {k: ("https://auth.truelayer-sandbox.com" if k == "TrueLayer__AuthBaseUrl" else
                       "https://api.truelayer-sandbox.com" if k == "TrueLayer__ApiBaseUrl" else "http://127.0.0.1:9")
                   for k in guard.PROVIDER_KEYS[provider]}
            env[key] = url
            self.assertTrue(guard.check(provider, env), f"{url} must be refused")

    def test_sandbox_and_local_addresses_pass(self):
        self.assertEqual([], guard.check("binance", {"Binance__BaseUrl": "https://testnet.binance.vision"}))
        self.assertEqual([], guard.check("truelayer", {"TrueLayer__AuthBaseUrl": "https://auth.truelayer-sandbox.com",
                                                       "TrueLayer__ApiBaseUrl": "https://api.truelayer-sandbox.com"}))
        self.assertEqual([], guard.check("monobank", {"Monobank__BaseUrl": "http://127.0.0.1:8123"}))

    def test_unset_address_is_refused_because_most_api_defaults_are_production(self):
        self.assertTrue(guard.check("monobank", {}))
        self.assertTrue(guard.check("binance", {}))

    def test_lookalike_hosts_are_refused(self):
        for url in ("https://testnet.binance.vision.evil.example", "https://api.binance.com@testnet.binance.vision",
                    "http://testnet.binance.vision", "https://api.binance.com./", "https://localhost.evil.example"):
            self.assertTrue(guard.check("binance", {"Binance__BaseUrl": url}), url)

    def test_uppercase_sandbox_host_passes_and_uppercase_production_does_not(self):
        self.assertEqual([], guard.check("binance", {"Binance__BaseUrl": "https://TESTNET.binance.vision"}))
        self.assertTrue(guard.check("binance", {"Binance__BaseUrl": "https://API.BINANCE.COM"}))


class ScrubTests(unittest.TestCase):
    def test_secrets_and_identifiers_are_removed(self):
        log = "\n".join([
            '{"@m":"call failed X-Token: uLpq9Vw3sampleTokenValue"}',
            'Authorization: Bearer abcdefghijklmnop1234',
            "iban UA213223130000026007233566001 owner anna@example.org",
            "key -----BEGIN " + "PRIVATE KEY-----\nMIIEvQIBADANBgkq\n-----END " + "PRIVATE KEY-----",
            "jwt " + ".".join(["eyJhbGciOiJIUzI1NiJ9", "eyJzdWIiOiIxMjM0NTY3OCJ9", "abcDEF123_-"]),
            "apiKey=ZXhhbXBsZWtleXZhbHVl&other=1",
        ])
        out = scrub.scrub(log, ["ZXhhbXBsZWtleXZhbHVl"])
        for leaked in ("uLpq9Vw3sampleTokenValue", "abcdefghijklmnop1234", "UA213223130000026007233566001",
                       "anna@example.org", "MIIEvQIBADANBgkq", "eyJzdWIi", "ZXhhbXBsZWtleXZhbHVl"):
            self.assertNotIn(leaked, out)

    def test_ordinary_log_text_is_kept(self):
        line = '{"@l":"Error","@m":"Monobank API error (503) for account 3f2b1c9e-0000-4000-8000-000000000001"}'
        self.assertEqual(line, scrub.scrub(line))

    def test_request_urls_and_migration_ids_are_kept(self):
        # Intent: a failing call and a failing migration stay named in the kept log.
        url = "Sending HTTP request GET http://127.0.0.1:40615/personal/statement/sandboxAccountBlack01/1766000000/1768000000"
        migration = "Applying migration 20261220162059_M009_SyncDaysWithAVeryLongDescriptiveMigrationName"
        self.assertEqual(url, scrub.scrub(url))
        self.assertEqual(migration, scrub.scrub(migration))

    def test_a_bare_key_blob_is_removed(self):
        self.assertNotIn("Zm9vYmFyYmF6cXV4MTIzNDU2Nzg5MEFCQ0RFRkdISUpLTE1O", scrub.scrub("key Zm9vYmFyYmF6cXV4MTIzNDU2Nzg5MEFCQ0RFRkdISUpLTE1O end"))


class ErrorJudgementTests(unittest.TestCase):
    """Intent: the run fails when the API logs at Error after the connect call, and only then."""

    LOG = "\n".join([
        '{"@t":"2026-12-28T09:01:02.7480000Z","@m":"Failed executing DbCommand SELECT MigrationId FROM __EFMigrationsHistory","@l":"Error"}',
        '{"@t":"2026-12-28T09:03:49.5870000Z","@m":"Sending HTTP request GET /personal/client-info"}',
        '{"@t":"2026-12-28T09:04:00.9960000Z","@m":"An exception occurred while saving changes","@l":"Error"}',
        '{"@t":"2026-12-28T09:04:01.0000000Z","@m":"Unhandled crash","@l":"Fatal"}',
        'not json at all',
    ])

    def test_only_error_and_fatal_events_from_connect_on_count(self):
        with tempfile.TemporaryDirectory() as d:
            log = Path(d) / "api.log"
            log.write_text(self.LOG)
            found = sync.error_lines(log, "2026-12-28T09:03:49")
        self.assertEqual(["Error: An exception occurred while saving changes", "Fatal: Unhandled crash"], found)


class ReplayTests(unittest.TestCase):
    def test_statement_entries_are_rebased_and_windowed(self):
        now = 1_800_000_000
        d = ROOT / "tests" / "sandbox" / "replies" / "monobank"
        entries = replay_server.statement_entries(d, now - 10 * 86400, now, now)
        raw = json.loads((d / "statement.json").read_text())
        self.assertEqual(sum(1 for e in raw if e["daysAgo"] <= 10), len(entries))
        self.assertTrue(all(now - 10 * 86400 <= e["time"] <= now and "daysAgo" not in e for e in entries))


if __name__ == "__main__":
    unittest.main()
