"""Hook-source edge cases for scripts/harness/attribution.py that the window fixture does not reach.

`test_attribution.py` pins the two common shapes (a log that was read, a log that is absent). The two
below are the ones that decide a prune wrongly if they fall to the other side:

  * a log that exists and is empty IS measured — zero fires is then a real retire signal;
  * a log that exists but cannot be read is NOT measured, and says so instead of aborting the cycle.

Run: tests/harness/run.sh
"""
import calendar
import importlib.util
import os
import tempfile
import unittest

REPO = os.path.realpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
spec = importlib.util.spec_from_file_location(
    "attribution", os.path.join(REPO, "scripts", "harness", "attribution.py"))
attribution = importlib.util.module_from_spec(spec)
spec.loader.exec_module(attribution)


ALL_TIME = (0, 2 ** 40)


class HookSources(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)

    def test_an_empty_log_is_measured_with_zero_fires(self):
        path = os.path.join(self.tmp.name, "hooks.log.jsonl")
        open(path, "w").close()
        warnings = []
        hooks = attribution.summarize_hooks([path], warnings, ALL_TIME)
        self.assertIs(True, hooks["measured"])
        self.assertEqual([{"path": path, "present": True, "lines": 0}], hooks["sources"])
        self.assertEqual((0, 0, {}), (hooks["total_fires"], hooks["total_blocks"], hooks["per_hook"]))
        self.assertEqual([], warnings)

    def test_blank_lines_do_not_count_as_fires_or_as_corruption(self):
        path = os.path.join(self.tmp.name, "hooks.log.jsonl")
        with open(path, "w", encoding="utf-8") as fh:
            fh.write('\n{"ts":"2026-11-20T00:00:00Z","hook":"Stop","decision":"allow"}\n\n')
        warnings = []
        hooks = attribution.summarize_hooks([path], warnings, ALL_TIME)
        self.assertEqual((1, 0), (hooks["total_fires"], hooks["corrupt_lines"]))
        self.assertEqual([], warnings)

    def test_an_unreadable_log_is_unmeasured_and_reported_not_fatal(self):
        path = os.path.join(self.tmp.name, "a-directory-not-a-log")
        os.mkdir(path)  # opening it raises IsADirectoryError, an OSError that is not FileNotFoundError
        warnings = []
        hooks = attribution.summarize_hooks([path], warnings, ALL_TIME)
        self.assertIs(False, hooks["measured"])
        self.assertEqual([{"path": path, "present": False, "lines": 0}], hooks["sources"])
        self.assertEqual(1, len(warnings), warnings)
        self.assertEqual("hooks-log", warnings[0]["source"])
        self.assertTrue(warnings[0]["problem"].startswith("unreadable:"), warnings[0])

    def test_only_records_inside_the_window_count_and_an_unplaceable_one_is_corrupt(self):
        """Oracle: the three ts values below, read against the window bounds by hand. The log outlives
        the window, so a record from before it or after it belongs to another cycle."""
        path = os.path.join(self.tmp.name, "hooks.log.jsonl")
        with open(path, "w", encoding="utf-8") as fh:
            for ts, decision in (("2026-11-18T00:00:00Z", "block:before"),
                                 ("2026-11-20T12:00:00Z", "block:inside"),
                                 ("2026-11-22T00:00:00Z", "allow"),
                                 ("2026-12-01T00:00:00Z", "block:after")):
                fh.write('{"ts":"%s","hook":"Stop","decision":"%s"}\n' % (ts, decision))
            fh.write('{"ts":"yesterday","hook":"Stop","decision":"block:unplaceable"}\n')
        lo = calendar.timegm((2026, 11, 20, 0, 0, 0))
        hi = calendar.timegm((2026, 11, 22, 0, 0, 0))
        warnings = []
        hooks = attribution.summarize_hooks([path], warnings, (lo, hi))
        self.assertEqual({"Stop": {"fires": 2, "blocks": 1, "decisions": {"block": 1, "allow": 1}}},
                         hooks["per_hook"])
        self.assertEqual((2, 1, 1), (hooks["total_fires"], hooks["total_blocks"], hooks["corrupt_lines"]))
        self.assertEqual([5], [w["line"] for w in warnings])

    def test_a_window_with_no_runs_counts_no_fires(self):
        path = os.path.join(self.tmp.name, "hooks.log.jsonl")
        with open(path, "w", encoding="utf-8") as fh:
            fh.write('{"ts":"2026-11-20T00:00:00Z","hook":"Stop","decision":"block:red"}\n')
        hooks = attribution.summarize_hooks([path], [], (0, -1))
        self.assertEqual((0, 0, True), (hooks["total_fires"], hooks["total_blocks"], hooks["measured"]))

    def test_the_default_hook_log_is_this_repo_tree(self):
        """One path is one working tree: the default must resolve from the script, not the cwd."""
        self.assertEqual(os.path.join(REPO, ".claude", "hooks.log.jsonl"), attribution.DEFAULT_HOOKS_LOG)


if __name__ == "__main__":
    unittest.main()
