"""Tests for scripts/harness/outcome_metrics.py and the scorecard's outcome table (issue #1624).

Intent, from the issue: fix share per week, bugs found after merge (a fix whose cause was merged in the
prior 30 days) and issue-to-deploy time, written to one data file the scorecard reads without
computing anything itself. Issue #1623 adds the unattended sync streak (Done measure 1) to that file "so
the dashboard can read it"; the file is public, so it carries counts, never an account.

Allowed case: a throwaway git history with known dates gives the weeks, shares and escaped counts worked
out by hand below; the page renders the data file's rows.
A sync streak reading lands in the week of its asOf day, and a rerun keeps earlier weeks' readings.
Blocked case: a fix whose cause is older than 30 days, or that only adds lines, is not an escaped bug;
a data file the page cannot read (missing, wrong schema version) renders a warning, never an empty table;
no account id or provider from the reading reaches the file.

Run: tests/harness/run.sh — the render cases need `node` on PATH.
"""
import datetime
import importlib.util
import json
import os
import shutil
import subprocess
import tempfile
import unittest

from test_scorecard import DOM, PAGE_TEXT, rows

REPO = os.path.realpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
spec = importlib.util.spec_from_file_location(
    "outcome_metrics", os.path.join(REPO, "scripts", "harness", "outcome_metrics.py"))
metrics = importlib.util.module_from_spec(spec)
spec.loader.exec_module(metrics)

HOUR = 3600
ACCOUNT_IDS = ("0f3c2a8e-5b7d-4e21-9c1a-6d2f8b4e7a10", "7a9e1c44-2d3b-4f6a-8e5c-1b0d9f2a3c57",
               "c41d7e09-8a2f-4b3c-9d6e-5f1a2b3c4d5e")


def sync_streaks_answer(as_of, *current_days):
    """An answer of GET /api/v1/fleet/sync-streaks, field for field: two bank accounts and an IBKR Flex feed."""
    day = datetime.date.fromisoformat(as_of)
    feeds = (("monobank", "monobank", "BankAccount"), ("monobank", "monobank", "BankAccount"),
             ("ibkr-flex", "ibkr", "IBKRFlexCredential"))
    accounts = [{"provider": provider, "institution": institution, "kind": kind, "id": ACCOUNT_IDS[i],
                 "currentDays": days, "longestDays": max(days, 16),
                 "lastResetReason": None if days >= 14 else "missed_sync",
                 "lastResetOn": None if days >= 14 else str(day - datetime.timedelta(days=days)),
                 "trackedSince": "2026-09-20", "awaitingReconsent": False, "meetsTarget": days >= 14}
                for i, ((provider, institution, kind), days) in enumerate(zip(feeds, current_days))]
    return {"asOf": as_of, "targetDays": 14, "allMeetTarget": all(a["meetsTarget"] for a in accounts),
            "accounts": accounts}


def epoch(iso):
    return metrics.parse_ts(iso)


def commit(repo, when, subject, files):
    for name, text in files.items():
        with open(os.path.join(repo, name), "w", encoding="utf-8") as fh:
            fh.write(text)
    env = dict(os.environ, GIT_AUTHOR_NAME="t", GIT_AUTHOR_EMAIL="t@example.com",
               GIT_COMMITTER_NAME="t", GIT_COMMITTER_EMAIL="t@example.com",
               GIT_AUTHOR_DATE=when, GIT_COMMITTER_DATE=when)
    subprocess.run(["git", "-C", repo, "add", "-A"], check=True, env=env)
    subprocess.run(["git", "-C", repo, "commit", "-q", "-m", subject], check=True, env=env)
    return subprocess.run(["git", "-C", repo, "rev-parse", "HEAD"], check=True, capture_output=True,
                          text=True).stdout.strip()


def lines(*rows_):
    return "".join(r + "\n" for r in rows_)


class WeeklyHistory(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.mkdtemp()
        repo = cls.repo = os.path.join(cls.tmp, "r")
        os.mkdir(repo)
        subprocess.run(["git", "-C", repo, "init", "-q", "-b", "main"], check=True)
        app = lines("a1", "a2", "a3", "a4")
        # 2026-10-05 is a Monday: ISO week 41.
        commit(repo, "2026-10-05T10:00:00Z", "feat(app): add app", {"app.py": app})
        commit(repo, "2026-10-06T10:00:00Z", "docs: describe app", {"README.md": "x\n"})
        # Rewrites a3, written 5 days earlier: an escaped bug.
        commit(repo, "2026-10-10T10:00:00Z", "fix(app): correct a3", {"app.py": lines("a1", "a2", "a3 fixed", "a4")})
        # Week 49. A fix that only adds a line removes nothing, so it names no cause.
        commit(repo, "2026-12-01T10:00:00Z", "feat: add b", {"b.py": lines("b1", "b2")})
        commit(repo, "2026-12-02T10:00:00Z", "fix: add missing b3", {"b.py": lines("b1", "b2", "b3")})
        # Week 51 (2026-12-20 is the Sunday). a1 dates from 2026-10-05, 76 days earlier: not escaped.
        commit(repo, "2026-12-20T10:00:00Z", "fix!: correct a1", {"app.py": lines("a1 fixed", "a2", "a3 fixed", "a4")})

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp)

    def build(self, fetch=None, sync_streaks=None, previous=None):
        return metrics.build(self.repo, "main", "2026-10-01", fetch or (lambda since: ([], {}, [])),
                             sync_streaks, previous)

    def test_fix_share_and_escaped_bugs_per_iso_week(self):
        weeks = {w["week"]: w for w in self.build()["weeks"]}
        self.assertEqual(["2026-W41", "2026-W49", "2026-W51"], sorted(weeks))
        w41, w49, w51 = weeks["2026-W41"], weeks["2026-W49"], weeks["2026-W51"]
        self.assertEqual((1, 1, 1, 0.5, 1, 0), (w41["feat"], w41["fix"], w41["other"], w41["fix_share"],
                                                 w41["escaped_bugs"], w41["unattributed_fixes"]))
        self.assertEqual((1, 1, 0.5, 0, 1), (w49["feat"], w49["fix"], w49["fix_share"],
                                             w49["escaped_bugs"], w49["unattributed_fixes"]))
        self.assertEqual((0, 1, 1.0, 0, 0), (w51["feat"], w51["fix"], w51["fix_share"],
                                             w51["escaped_bugs"], w51["unattributed_fixes"]))
        self.assertEqual("2026-10-05", w41["start"])

    def test_week_with_no_feat_or_fix_has_no_share(self):
        repo = tempfile.mkdtemp()
        try:
            subprocess.run(["git", "-C", repo, "init", "-q", "-b", "main"], check=True)
            commit(repo, "2026-10-05T10:00:00Z", "chore: bump", {"x": "1\n"})
            week = metrics.build(repo, "main", "2026-10-01", lambda s: ([], {}, []))["weeks"][0]
            self.assertIsNone(week["fix_share"])
        finally:
            shutil.rmtree(repo)

    def test_issue_to_deploy_is_attributed_to_the_week_of_the_deploy(self):
        head = subprocess.run(["git", "-C", self.repo, "rev-parse", "main~1"], check=True,
                              capture_output=True, text=True).stdout.strip()
        opened = epoch("2026-12-01T00:00:00Z")
        deploy = epoch("2026-12-02T12:00:00Z")  # 36 hours later, week 49

        def fetch(since):
            return [{"merge": head, "issues": [7]}], {7: opened}, [(deploy, head)]
        week = {w["week"]: w for w in self.build(fetch)["weeks"]}["2026-W49"]
        self.assertEqual({"issues": 1, "median_hours": 36.0, "p90_hours": 36.0}, week["issue_to_deploy"])


    def test_sync_streak_reading_is_filed_under_its_week_as_counts_only(self):
        data = self.build(sync_streaks=sync_streaks_answer("2026-12-20", 16, 2, 9))
        weeks = {w["week"]: w for w in data["weeks"]}
        # 2026-12-20 is the Sunday of week 51; one of three accounts is at 14 days or more.
        self.assertEqual({"as_of": "2026-12-20", "target_days": 14, "accounts": 3, "meeting_target": 1,
                          "shortest_days": 2, "all_meet_target": False}, weeks["2026-W51"]["sync_streak"])
        self.assertIsNone(weeks["2026-W49"]["sync_streak"])
        text = json.dumps(data)
        for leaked in ACCOUNT_IDS + ("monobank", "ibkr"):
            self.assertNotIn(leaked, text)

    def test_rerun_keeps_earlier_weeks_readings_and_a_later_one_replaces_its_week(self):
        first = self.build(sync_streaks=sync_streaks_answer("2026-10-07", 3, 3, 3))
        second = self.build(sync_streaks=sync_streaks_answer("2026-12-16", 9, 2, 9), previous=first)
        third = self.build(sync_streaks=sync_streaks_answer("2026-12-20", 16, 15, 14), previous=second)
        weeks = {w["week"]: w["sync_streak"] for w in third["weeks"]}
        self.assertEqual(("2026-10-07", 3), (weeks["2026-W41"]["as_of"], weeks["2026-W41"]["shortest_days"]))
        self.assertEqual({"as_of": "2026-12-20", "target_days": 14, "accounts": 3, "meeting_target": 3,
                          "shortest_days": 14, "all_meet_target": True}, weeks["2026-W51"])

    def test_reading_in_a_week_with_no_commit_gets_a_row_of_its_own(self):
        # 2026-11-04 is in week 45, when main received no commit.
        weeks = {w["week"]: w for w in self.build(sync_streaks=sync_streaks_answer("2026-11-04", 5, 5, 5))["weeks"]}
        w45 = weeks["2026-W45"]
        self.assertEqual((0, 0, 0, None), (w45["feat"], w45["fix"], w45["other"], w45["fix_share"]))
        self.assertEqual(5, w45["sync_streak"]["shortest_days"])


class IssueToDeploy(unittest.TestCase):
    def test_last_closing_pull_request_decides_and_undeployed_ones_are_left_out(self):
        opened = epoch("2026-12-01T00:00:00Z")
        position = {"m1": 0, "d1": 1, "m2": 2, "d2": 3, "m3": 4}
        prs = [{"merge": "m1", "issues": [1]}, {"merge": "m2", "issues": [1, 2]}, {"merge": "m3", "issues": [3]}]
        issues = {1: opened, 2: opened, 3: opened}
        deploys = [(opened + 10 * HOUR, "d1"), (opened + 30 * HOUR, "d2")]
        got = metrics.issue_to_deploy_hours(prs, issues, deploys, position)
        # Issue 1 waits for m2's deploy (30 h), issue 2 is m2 alone (30 h); m3 never deployed.
        self.assertEqual([("2026-W49", 30.0), ("2026-W49", 30.0)], got)

    def test_percentile_interpolates_between_ranks(self):
        self.assertEqual(25.0, metrics.percentile([10, 20, 30, 40], 0.5))
        self.assertEqual(37.0, metrics.percentile([10, 20, 30, 40], 0.9))


class ScorecardOutcomeTable(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        if not shutil.which("node"):
            raise unittest.SkipTest("node is required to execute the scorecard's render")

    def render(self, data=None):
        with tempfile.TemporaryDirectory() as tmp:
            page = os.path.join(tmp, "page.html")
            with open(page, "w", encoding="utf-8") as fh:
                fh.write(PAGE_TEXT)
            args = ["node", DOM, page]
            if data is not None:
                path = os.path.join(tmp, "outcome-metrics.json")
                with open(path, "w", encoding="utf-8") as fh:
                    json.dump(data, fh)
                args.append(path)
            proc = subprocess.run(args, capture_output=True, text=True, timeout=60)
        self.assertEqual(0, proc.returncode, proc.stderr)
        out = json.loads(proc.stdout)
        self.assertEqual([], out["errors"])
        return out["elements"]

    @staticmethod
    def week(name, start, feat, fix, share, escaped, hours, sync_streak=None):
        return {"week": name, "start": start, "feat": feat, "fix": fix, "other": 0, "escaped_bugs": escaped,
                "unattributed_fixes": 0, "fix_share": share,
                "issue_to_deploy": {"issues": 2, "median_hours": hours, "p90_hours": hours + 1},
                "sync_streak": sync_streak}

    def test_rows_come_from_the_data_file_newest_week_first(self):
        data = {"schema_version": 1, "source": {"base": "main", "head": "abcdef0123456789", "since": "2026-09-01",
                                                 "escape_window_days": 30},
                "weeks": [self.week("2026-W48", "2026-11-23", 3, 1, 0.25, 0, 20.5),
                          self.week("2026-W49", "2026-11-30", 1, 1, 0.5, 1, 36.0,
                                    {"as_of": "2026-12-03", "target_days": 14, "accounts": 3, "meeting_target": 1,
                                     "shortest_days": 2, "all_meet_target": False})]}
        els = self.render(data)
        table = rows(els["outcomes"])
        self.assertEqual(["2026-W49", "2026-11-30", "1", "1", "50%", "1", "0", "2", "36", "37", "3", "1", "2"], table[1])
        # A week with no streak reading shows dashes, not zeros.
        self.assertEqual(["2026-W48", "2026-11-23", "3", "1", "25%", "0", "0", "2", "20.5", "21.5", "-", "-", "-"], table[2])
        self.assertIn("abcdef0", els["outcomes-source"])

    def test_missing_file_warns_instead_of_rendering_an_empty_table(self):
        els = self.render(None)
        self.assertEqual("", els["outcomes"])
        self.assertIn("HTTP 404", els["outcomes-source"])

    def test_unknown_schema_version_warns(self):
        els = self.render({"schema_version": 2, "weeks": []})
        self.assertEqual("", els["outcomes"])
        self.assertIn("schema version 1", els["outcomes-source"])

    def test_week_label_is_escaped(self):
        data = {"schema_version": 1, "source": {"head": "abcdef0", "since": "x"},
                "weeks": [self.week("<img src=x>", "2026-11-30", 1, 1, 0.5, 0, 1.0)]}
        self.assertNotIn("<img", self.render(data)["outcomes"])


if __name__ == "__main__":
    unittest.main()
