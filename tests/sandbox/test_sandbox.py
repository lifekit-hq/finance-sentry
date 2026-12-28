"""Tests for the nightly sandbox run's guard, scrubber and replay server.

Intent: LIS-295 part fs-sandbox, "refuse to start the run with a production address" and "a failing run
keeps a scrubbed log". Run: python3 -m unittest discover -s tests/sandbox
"""
import json
import re
import subprocess
import sys
import threading
import unittest
import urllib.request
from datetime import datetime, timezone
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "sandbox"))
import guard  # noqa: E402
import replay_server  # noqa: E402
import scrub  # noqa: E402
import sync  # noqa: E402
import base64  # noqa: E402
import tempfile  # noqa: E402
import urllib.error  # noqa: E402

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


class EnableBankingKeyCheckTests(unittest.TestCase):
    """Intent: Enable Banking's sandbox and production share api.enablebanking.com, so the run may use that
    host only with a key Enable Banking itself reports as a SANDBOX application's."""

    SHARED = "https://api.enablebanking.com"

    def env(self, **extra):
        return {"EnableBanking__ApiBaseUrl": self.SHARED, "EnableBanking__ApplicationId": "app-1",
                "EnableBanking__PrivateKeyPem": "pem", **extra}

    def test_a_sandbox_key_passes_and_a_production_key_is_refused(self):
        self.assertEqual([], guard.check("enablebanking", self.env(), lambda base, app, pem: "SANDBOX"))
        refusal = guard.check("enablebanking", self.env(), lambda base, app, pem: "PRODUCTION")
        self.assertEqual(["the Enable Banking key belongs to a PRODUCTION application, not a SANDBOX one"], refusal)

    def test_the_shared_host_without_a_key_or_with_an_unreadable_answer_is_refused(self):
        no_key = {"EnableBanking__ApiBaseUrl": self.SHARED}
        self.assertTrue(guard.check("enablebanking", no_key, lambda *a: "SANDBOX"))

        def unreachable(*_):
            raise urllib.error.URLError("Connection refused")
        self.assertIn("could not ask Enable Banking", guard.check("enablebanking", self.env(), unreachable)[0])

    def test_a_lookalike_of_the_shared_host_never_reaches_the_key_check(self):
        for url in ("https://api.enablebanking.com.evil.example", "http://api.enablebanking.com",
                    "https://x@api.enablebanking.com"):
            self.assertTrue(guard.check("enablebanking", self.env(EnableBanking__ApiBaseUrl=url),
                                        lambda *a: "SANDBOX"), url)

    def test_the_environment_is_read_with_a_jwt_the_key_signs(self):
        with tempfile.TemporaryDirectory() as d:
            key, pub = Path(d) / "key.pem", Path(d) / "pub.pem"
            subprocess.run(["openssl", "genpkey", "-algorithm", "RSA", "-pkeyopt", "rsa_keygen_bits:2048",
                            "-out", str(key)], check=True, capture_output=True)
            subprocess.run(["openssl", "pkey", "-in", str(key), "-pubout", "-out", str(pub)], check=True,
                           capture_output=True)
            seen = []

            class Application(BaseHTTPRequestHandler):
                def do_GET(self):  # noqa: N802
                    head, body, sig = self.headers["Authorization"].removeprefix("Bearer ").split(".")
                    sig_file = Path(d) / "sig"
                    sig_file.write_bytes(base64.urlsafe_b64decode(sig + "=" * (-len(sig) % 4)))
                    ok = subprocess.run(["openssl", "dgst", "-sha256", "-verify", str(pub), "-signature",
                                         str(sig_file)], input=f"{head}.{body}".encode(), capture_output=True)
                    claims = json.loads(base64.urlsafe_b64decode(head + "=" * (-len(head) % 4)))
                    seen.append((self.path, claims.get("kid"), ok.returncode))
                    data = json.dumps({"kid": claims.get("kid"), "environment": "SANDBOX"}).encode()
                    self.send_response(200 if ok.returncode == 0 else 401)
                    self.send_header("Content-Length", str(len(data)))
                    self.end_headers()
                    self.wfile.write(data)

                def log_message(self, *args):
                    pass

            server = ThreadingHTTPServer(("127.0.0.1", 0), Application)
            threading.Thread(target=server.serve_forever, daemon=True).start()
            try:
                environment = guard.enable_banking_environment(
                    f"http://127.0.0.1:{server.server_address[1]}", "app-1", key.read_text())
            finally:
                server.shutdown()
                server.server_close()
        self.assertEqual("SANDBOX", environment)
        self.assertEqual([("/application", "app-1", 0)], seen)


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


class JobFailureTests(unittest.TestCase):
    """Intent: a wrong provider address fails the run with a reason that names the failing call. The IBKR sync
    runs as a background job, whose failure the API logs only as Hangfire's retry warning (events as the
    wrong-address drill logged them, stack traces cut)."""

    LOG = "\n".join([
        '{"@t":"2026-12-28T15:08:35.8201076Z","@m":"Failed to determine the https port for redirect.","@i":"ca76cc21","@l":"Warning","EventId":{"Id":3,"Name":"FailedToDeterminePort"},"SourceContext":"Microsoft.AspNetCore.HttpsPolicy.HttpsRedirectionMiddleware","RequestPath":"/api/v1/health/ready","module":"app","app":"finance-sentry"}',
        '{"@t":"2026-12-28T15:08:36.0377564Z","@m":"HTTP \\"POST\\" \\"/api/v1/brokerage/ibkr/flex/connect\\" responded 204 in 122.4024 ms","@i":"62d0885c","StatusCode":204,"SourceContext":"Serilog.AspNetCore.RequestLoggingMiddleware"}',
        '{"@t":"2026-12-28T15:08:36.1503388Z","@m":"Failed to process the job \'4\': an exception occurred. Retry attempt 1 of 10 will be performed in 00:00:26.","@i":"3b5ca34b","@l":"Warning","@x":"System.Net.Http.HttpRequestException: Connection refused (127.0.0.1:9)\\n ---> System.Net.Sockets.SocketException (111): Connection refused\\n   at System.Net.Sockets.Socket.AwaitableSocketAsyncEventArgs.ThrowException(SocketError error, CancellationToken cancellationToken)","SourceContext":"Hangfire.AutomaticRetryAttribute","module":"app","app":"finance-sentry"}',
        '{"@t":"2026-12-28T15:09:05.6869648Z","@m":"Failed to process the job \'4\': an exception occurred. Retry attempt 2 of 10 will be performed in 00:01:00.","@i":"3b5ca34b","@l":"Warning","@x":"System.Net.Http.HttpRequestException: Connection refused (127.0.0.1:9)\\n ---> System.Net.Sockets.SocketException (111): Connection refused","SourceContext":"Hangfire.AutomaticRetryAttribute","module":"app","app":"finance-sentry"}',
    ])

    def test_each_failed_job_attempt_gives_its_exception_and_other_warnings_do_not_count(self):
        with tempfile.TemporaryDirectory() as d:
            log = Path(d) / "api.log"
            log.write_text(self.LOG)
            found = sync.job_failures(log, "2026-12-28T15:08:35")
        self.assertEqual(["System.Net.Http.HttpRequestException: Connection refused (127.0.0.1:9)"] * 2, found)


class ReplayTests(unittest.TestCase):
    def test_statement_entries_are_rebased_and_windowed(self):
        now = 1_800_000_000
        d = ROOT / "tests" / "sandbox" / "replies" / "monobank"
        entries = replay_server.statement_entries(d, now - 10 * 86400, now, now)
        raw = json.loads((d / "statement.json").read_text())
        self.assertEqual(sum(1 for e in raw if e["daysAgo"] <= 10), len(entries))
        self.assertTrue(all(now - 10 * 86400 <= e["time"] <= now and "daysAgo" not in e for e in entries))


class IbkrReplayTests(unittest.TestCase):
    """Intent: IBKR paper accounts get no Flex Web Service token, so the nightly run replays a recorded Flex
    statement through the API's own Flex client, current enough for the API to apply its holdings."""

    def test_the_statement_dates_are_written_relative_to_today(self):
        xml = replay_server.flex_statement(ROOT / "tests" / "sandbox" / "replies" / "ibkr",
                                           datetime(2026, 12, 28, tzinfo=timezone.utc))
        self.assertIn('fromDate="20261128" toDate="20261227"', xml)
        self.assertIn('whenGenerated="20261228;020000"', xml)
        self.assertIsNone(re.search(r"\{day-\d+\}", xml))

    def test_a_statement_is_served_after_one_in_progress_poll_and_a_wrong_token_is_refused(self):
        server = ThreadingHTTPServer(("127.0.0.1", 0), replay_server.make_ibkr_handler(
            "tok-1", ROOT / "tests" / "sandbox" / "replies" / "ibkr"))
        server.RequestHandlerClass.log_message = lambda *a: None
        threading.Thread(target=server.serve_forever, daemon=True).start()
        base = f"http://127.0.0.1:{server.server_address[1]}"

        def get(path):
            with urllib.request.urlopen(base + path, timeout=10) as r:
                return r.read().decode()
        try:
            refused = get("/SendRequest?t=wrong&q=900001&v=3")
            ack = get("/SendRequest?t=tok-1&q=900001&v=3")
            ref = ack.split("<ReferenceCode>")[1].split("<")[0]
            first = get(f"/GetStatement?t=tok-1&q={ref}&v=3")
            second = get(f"/GetStatement?t=tok-1&q={ref}&v=3")
        finally:
            server.shutdown()
            server.server_close()
        self.assertIn("<ErrorCode>1015</ErrorCode>", refused)
        self.assertIn("<Status>Success</Status>", ack)
        self.assertIn("<ErrorCode>1019</ErrorCode>", first)
        self.assertTrue(second.lstrip().startswith("<?xml") and "<FlexQueryResponse" in second)


if __name__ == "__main__":
    unittest.main()
