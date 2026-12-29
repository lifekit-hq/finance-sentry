"""Tests for the nightly sandbox run's guard, scrubber and replay server.

Intent: LIS-295 part fs-sandbox, "refuse to start the run with a production address" and "a failing run
keeps a scrubbed log". Run: python3 -m unittest discover -s tests/sandbox
"""
import hashlib
import hmac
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
    """Intent: a startup fault that leaves the API up fails the run, so Error and Fatal events count from the
    API's start and not from the connect call; lower levels never count. The events are a fresh start's as the
    API logs them (messages cut), with the seed failure a drill run of this sync logged: startup caught it and
    went on."""

    CONNECTED_AT = "2026-12-28T23:32:40"
    LOG = "\n".join([
        '{"@t":"2026-12-28T23:31:11.4080112Z","@m":"Failed executing DbCommand (\\"131\\"ms) SELECT \\"MigrationId\\", \\"ProductVersion\\" FROM public.\\"__EFMigrationsHistory\\"","@i":"627a98df","EventId":{"Id":20102,"Name":"Microsoft.EntityFrameworkCore.Database.Command.CommandError"},"SourceContext":"Microsoft.EntityFrameworkCore.Database.Command","module":"app","app":"finance-sentry"}',
        '{"@t":"2026-12-28T23:31:45.5205334Z","@m":"The property \'\\"InvestmentThesis\\".\\"InvalidationTriggers\\"\' is a collection or enumeration type with a value converter but with no value comparer.","@i":"990d0533","@l":"Warning","SourceContext":"Microsoft.EntityFrameworkCore.Model.Validation","module":"app","app":"finance-sentry"}',
        '{"@t":"2026-12-28T23:32:17.6420000Z","@m":"Merchant brand seeding failed. Startup will continue.","@i":"fb70854e","@l":"Error","@x":"Microsoft.EntityFrameworkCore.DbUpdateException: An error occurred while saving the entity changes. See the inner exception for details.\\n ---> Npgsql.PostgresException (0x80004005): 23514: new row for relation \\"merchant_brands\\" violates check constraint \\"sandbox_drill_fault\\"","SourceContext":"FinanceSentry.API","module":"API","app":"finance-sentry"}',
        '{"@t":"2026-12-28T23:32:32.1222474Z","@m":"HTTP \\"GET\\" \\"/api/v1/health/ready\\" responded 503 in 612.6358 ms","@i":"62d0885c","StatusCode":503,"SourceContext":"Serilog.AspNetCore.RequestLoggingMiddleware","module":"app","app":"finance-sentry"}',
        '{"@t":"2026-12-28T23:32:40.2110000Z","@m":"HTTP \\"POST\\" \\"/api/v1/accounts/monobank/connect\\" responded 201 in 412.0001 ms","@i":"62d0885c","StatusCode":201,"SourceContext":"Serilog.AspNetCore.RequestLoggingMiddleware","module":"app","app":"finance-sentry"}',
        '{"@t":"2026-12-28T23:32:41.9960000Z","@m":"Monobank API error (503) for account 3f2b1c9e-0000-4000-8000-000000000001","@l":"Error","SourceContext":"FinanceSentry.Modules.BankSync","module":"app","app":"finance-sentry"}',
        '{"@t":"2026-12-28T23:32:42.0000000Z","@m":"Unhandled exception; process terminating","@l":"Fatal","module":"app","app":"finance-sentry"}',
        'not json at all',
    ])

    def test_error_and_fatal_events_count_from_the_api_start_and_lower_levels_do_not(self):
        with tempfile.TemporaryDirectory() as d:
            log = Path(d) / "api.log"
            log.write_text(self.LOG)
            found = sync.judge_log(log, self.CONNECTED_AT, [])
        self.assertEqual(["the API logged 3 Error or Fatal event(s); first: "
                          "Error: Merchant brand seeding failed. Startup will continue."], found)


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


def binance_code(body: str):
    """The code of a Binance error reply, or None for any other answer."""
    answer = json.loads(body)
    return answer.get("code") if isinstance(answer, dict) else None


class BinanceReplayTests(unittest.TestCase):
    """Intent: the captain chose to replay recorded Spot testnet replies on GitHub's hosted runners, which the
    testnet refuses; the replay must refuse what the testnet refuses and never send the API to the testnet."""

    KEY, SECRET = "replay-key-1", "replay-secret-1"
    DIR = ROOT / "tests" / "sandbox" / "replies" / "binance"

    def setUp(self):
        self.server = ThreadingHTTPServer(("127.0.0.1", 0), replay_server.make_binance_handler(
            self.KEY, self.DIR, self.SECRET))
        self.server.RequestHandlerClass.log_message = lambda *a: None
        threading.Thread(target=self.server.serve_forever, daemon=True).start()
        self.base = f"http://127.0.0.1:{self.server.server_address[1]}"

    def tearDown(self):
        self.server.shutdown()
        self.server.server_close()

    def signed(self, path, params="", key=KEY, secret=SECRET, timestamp=None, method="GET"):
        """A read signed the way Binance's docs sign one: HMAC-SHA256 of the query, hex."""
        stamp = timestamp if timestamp is not None else int(datetime.now(timezone.utc).timestamp() * 1000)
        query = f"{params}&recvWindow=5000&timestamp={stamp}".lstrip("&")
        query += "&signature=" + hmac.new(secret.encode(), query.encode(), hashlib.sha256).hexdigest()
        return self.fetch(f"{path}?{query}", {"X-MBX-APIKEY": key}, method)

    def fetch(self, path, headers=None, method="GET"):
        class Stay(urllib.request.HTTPRedirectHandler):
            def redirect_request(self, *args, **kwargs):
                return None
        req = urllib.request.Request(self.base + path, headers=headers or {}, method=method)
        try:
            with urllib.request.build_opener(Stay).open(req, timeout=10) as r:
                return r.status, r.headers, r.read().decode()
        except urllib.error.HTTPError as e:
            return e.code, e.headers, e.read().decode()

    def test_signed_reads_get_the_recorded_replies(self):
        trades = json.loads((self.DIR / "my-trades.json").read_text())
        symbol = sorted(trades)[0]
        status, _, account = self.signed("/api/v3/account")
        self.assertEqual(200, status)
        self.assertEqual(json.loads((self.DIR / "account.json").read_text()), json.loads(account))
        status, _, rows = self.signed("/api/v3/myTrades", f"symbol={symbol}&limit=1000")
        self.assertEqual((200, trades[symbol]), (status, json.loads(rows)))
        status, _, refused = self.signed("/api/v3/myTrades", "symbol=NOSUCHPAIRUSDT&limit=1000")
        self.assertEqual((400, -1121), (status, binance_code(refused)))

    def test_a_wrong_key_signature_or_timestamp_gets_binances_refusal(self):
        cases = {
            "wrong key": (self.signed("/api/v3/account", key="other-key"), 401, -2015),
            "wrong signature": (self.signed("/api/v3/account", secret="other-secret"), 400, -1022),
            "stale timestamp": (self.signed("/api/v3/account", timestamp=1_700_000_000_000), 400, -1021),
        }
        for name, ((status, _, body), want_status, want_code) in cases.items():
            self.assertEqual((want_status, want_code), (status, binance_code(body)), name)

    def test_sapi_paths_are_refused_and_a_redirect_stays_on_the_replay(self):
        status, _, _ = self.signed("/sapi/v1/capital/deposit/hisrec")
        self.assertEqual(404, status)
        status, headers, _ = self.signed("/sapi/v1/asset/get-funding-asset", method="POST")
        self.assertEqual((302, "/"), (status, headers["Location"]))
        status, _, home = self.fetch("/")
        self.assertEqual(200, status)
        with self.assertRaises(ValueError):
            json.loads(home)


if __name__ == "__main__":
    unittest.main()
