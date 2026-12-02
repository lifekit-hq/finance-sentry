"""Tests for the outer loop's prune edge: the archived cycle history and the retire status computed on it.

A retire condition is phrased over *two consecutive cycles*, so no single reading can decide one. The
history block in docs/harness/scorecard.html is the only record a later cycle can compare against, and
`attribution.py --archive-cycle` is what writes it.

Allowed case: a reading archives as the next cycle, two clean cycles in a row make a mechanism a prune
candidate, and a condition that failed in a cycle keeps the mechanism in force.

Blocked case: a cycle that never read its hook log, or never recorded the field a condition is phrased
against, must render "not measurable" and retire nothing — the same rule as the summary's `measured`
flag, one cycle up. Also blocked: `--archive-cycle` without a target, a target without the sentinels
(the page is left untouched), and a cycle value reaching innerHTML unescaped.

Run: tests/harness/run.sh   — the render cases need `node` on PATH, as test_scorecard.py does.
These imports resolve because run.sh discovers from this directory, which puts it on sys.path.
"""
import json
import os
import shutil
import subprocess
import tempfile
import unittest

from test_attribution import Fixture, attribution
from test_scorecard import DOM, PAGE_TEXT, rows

PAGE_STUB = ('<p>before</p><script type="application/json" id="summary">{}</script>\n'
             '/* cycles:begin */\nconst CYCLES = [];\n/* cycles:end */\n<p>after</p>')


def cycle(n, **over):
    """A condensed cycle record in the shape condense() writes: clean unless a test dirties it."""
    record = {
        "cycle": n, "date": "2026-12-%02d" % n, "note": None,
        "window": {"runs": 20, "requested": 20},
        "findings_total": 4,
        "findings_by_owner": {"disposition": 3, "gate_error": 1, "decomposition": 0, "harness_load": 0},
        "recurrence_by_class": {c: 0 for c in attribution.CLASSES},
        "review_rounds": {"mean": 1.5, "max": 2},
        "rebase_conflicts": 0,
        "hooks": {"measured": True, "corrupt_lines": 0, "sources": 1, "sources_absent": 0, "per_hook": {
            "PreToolUse": {"fires": 9, "blocks": 0, "decisions": {"allow": 9}},
            "PostToolUse": {"fires": 6, "blocks": 0, "decisions": {"fixed-clean": 6}},
            "Stop": {"fires": 4, "blocks": 0, "decisions": {"allow": 4}},
        }},
    }
    record.update(over)
    return record


def history_of(page_text, *records):
    """The committed page with its cycle history replaced by `records`."""
    payload = json.dumps(list(records), indent=2, sort_keys=True).replace("</", "<\\/")
    page, count = attribution.CYCLES_RE.subn(
        lambda m: m.group(1) + payload + m.group(3), page_text, count=1)
    assert count == 1, "the cycle history sentinels moved"
    return page


def cycles_in(page_text):
    match = attribution.CYCLES_RE.search(page_text)
    assert match, "no cycle history block"
    return json.loads(match.group(2).replace("<\\/", "</"))


class ArchiveCycle(Fixture):
    """The script side: --archive-cycle extends the history, or fails loudly without touching the page."""

    def page(self, body=PAGE_STUB):
        path = os.path.join(self.tmp.name, "page.html")
        with open(path, "w", encoding="utf-8") as fh:
            fh.write(body)
        return path

    def archive(self, path, *extra):
        return attribution.main(["--window", "3", "--state-dir", self.state, "--hooks-log", self.hooks,
                                 "--out", os.path.join(self.tmp.name, "o.json"),
                                 "--embed-into", path, "--archive-cycle"] + list(extra))

    def read(self, path):
        with open(path, encoding="utf-8") as fh:
            return fh.read()

    def test_a_reading_archives_as_the_first_cycle(self):
        path = self.page()
        self.assertEqual(0, self.archive(path, "--cycle-note", "fixture run"))
        body = self.read(path)
        self.assertTrue(body.startswith("<p>before</p>") and body.rstrip().endswith("<p>after</p>"))
        (record,) = cycles_in(body)
        self.assertEqual(1, record["cycle"])
        self.assertEqual("fixture run", record["note"])
        self.assertEqual({"runs": 3, "requested": 3}, record["window"])
        self.assertEqual({"disposition": 1, "gate_error": 2, "decomposition": 1, "harness_load": 1},
                         record["findings_by_owner"])
        self.assertEqual(1.33, record["review_rounds"]["mean"])
        self.assertEqual(2, record["rebase_conflicts"])
        self.assertEqual(2, record["recurrence_by_class"]["docs"])
        self.assertEqual("1970-01-01", record["date"], "the date comes from the last run in the window")

    def test_hook_counts_ride_along_so_a_later_cycle_can_read_them(self):
        path = self.page()
        self.assertEqual(0, self.archive(path))
        hooks = cycles_in(self.read(path))[0]["hooks"]
        self.assertIs(True, hooks["measured"])
        self.assertEqual(1, hooks["sources"])
        self.assertEqual(0, hooks["sources_absent"])
        self.assertEqual(1, hooks["corrupt_lines"], "the corrupted fixture line is still reported")
        self.assertEqual({"fires": 2, "blocks": 1, "decisions": {"block": 1, "skip": 1}},
                         hooks["per_hook"]["Stop"])

    def test_a_cycle_that_read_no_hook_log_archives_unmeasured(self):
        path = self.page()
        rc = attribution.main(["--window", "3", "--state-dir", self.state,
                               "--hooks-log", os.path.join(self.tmp.name, "absent.jsonl"),
                               "--out", os.path.join(self.tmp.name, "o.json"),
                               "--embed-into", path, "--archive-cycle"])
        self.assertEqual(0, rc)
        hooks = cycles_in(self.read(path))[0]["hooks"]
        self.assertIs(False, hooks["measured"])
        self.assertEqual((0, 1), (hooks["sources"], hooks["sources_absent"]))

    def test_a_partly_read_hook_log_archives_how_many_logs_were_absent(self):
        path = self.page()
        gone = [os.path.join(self.tmp.name, "gone%d.jsonl" % n) for n in range(5)]
        args = ["--window", "3", "--state-dir", self.state, "--hooks-log", self.hooks]
        for g in gone:
            args += ["--hooks-log", g]
        rc = attribution.main(args + ["--out", os.path.join(self.tmp.name, "o.json"),
                                      "--embed-into", path, "--archive-cycle"])
        self.assertEqual(0, rc)
        hooks = cycles_in(self.read(path))[0]["hooks"]
        self.assertEqual((1, 5), (hooks["sources"], hooks["sources_absent"]))

    def test_a_window_short_of_its_requested_runs_is_refused_and_archives_nothing(self):
        """5 requested, 3 exist: exit 2 with the reason on stderr, page byte-identical."""
        path = self.page()
        before = self.read(path)
        script = os.path.join(os.path.dirname(os.path.abspath(attribution.__file__)), "attribution.py")
        proc = subprocess.run(["python3", script, "--window", "5", "--state-dir", self.state,
                               "--hooks-log", self.hooks, "--embed-into", path, "--archive-cycle"],
                              capture_output=True, text=True, timeout=60)
        self.assertEqual(2, proc.returncode, proc.stdout)
        self.assertIn("incomplete window: 3 of 5 runs", proc.stderr)
        self.assertEqual(before, self.read(path), "a refused cycle must not touch the page")

    def test_the_next_archive_is_the_next_cycle_and_keeps_the_first(self):
        path = self.page()
        self.archive(path)
        self.archive(path)
        self.assertEqual([1, 2], [c["cycle"] for c in cycles_in(self.read(path))])

    def test_history_keeps_only_the_most_recent_cycles(self):
        path = self.page()
        for _ in range(attribution.MAX_CYCLES + 3):
            self.assertEqual(0, self.archive(path))
        kept = [c["cycle"] for c in cycles_in(self.read(path))]
        self.assertEqual(attribution.MAX_CYCLES, len(kept))
        self.assertEqual(attribution.MAX_CYCLES + 3, kept[-1], "numbering never restarts")

    def test_archive_without_a_target_exits_2(self):
        rc = attribution.main(["--window", "3", "--state-dir", self.state, "--hooks-log", self.hooks,
                               "--out", os.path.join(self.tmp.name, "o.json"), "--archive-cycle"])
        self.assertEqual(2, rc)

    def test_a_page_without_the_sentinels_exits_2_and_is_left_untouched(self):
        body = '<script type="application/json" id="summary">{}</script>'
        path = self.page(body)
        self.assertEqual(2, self.archive(path))
        self.assertEqual(body, self.read(path), "a half-written scorecard is worse than none")

    def test_the_committed_history_is_the_shape_the_script_writes(self):
        path = self.page()
        self.assertEqual(0, self.archive(path))
        written = cycles_in(self.read(path))[0]
        for record in cycles_in(PAGE_TEXT):
            self.assertEqual(set(written), set(record) - {"superseded_by"},
                             "cycle %r has fields --archive-cycle would not write" % record.get("cycle"))

    def test_the_committed_history_starts_at_cycle_one(self):
        committed = cycles_in(PAGE_TEXT)
        self.assertTrue(committed, "the first cycle must travel with the repo")
        self.assertEqual(list(range(1, len(committed) + 1)), [c["cycle"] for c in committed])


class NodeRender(unittest.TestCase):
    """Executes the page's own scripts over a given history. No tests of its own."""

    @classmethod
    def setUpClass(cls):
        if not shutil.which("node"):
            raise unittest.SkipTest("node is required to execute the scorecard's render")

    def render(self, page_text):
        with tempfile.TemporaryDirectory() as tmp:
            path = os.path.join(tmp, "page.html")
            with open(path, "w", encoding="utf-8") as fh:
                fh.write(page_text)
            proc = subprocess.run(["node", DOM, path], capture_output=True, text=True, timeout=60)
        self.assertEqual(0, proc.returncode, proc.stderr)
        out = json.loads(proc.stdout)
        self.assertEqual([], out["errors"], "the page must render without throwing")
        return out["elements"]


class RetireStatus(NodeRender):
    """The page side: the status column is computed from the history, and never retires on silence."""

    def status(self, *records):
        """{mechanism name: retire status} for a page whose history is `records`."""
        table = rows(self.render(history_of(PAGE_TEXT, *records))["mechs"])
        self.assertEqual("retire status", table[0][-1].lower())
        return {r[0]: r[-1] for r in table[1:]}

    def hook_backed(self, status):
        return {n: v for n, v in status.items() if "PreToolUse" in n or "Stop hook" in n}

    def test_every_mechanism_on_the_committed_page_has_a_status(self):
        for name, value in self.status(*cycles_in(PAGE_TEXT)).items():
            self.assertTrue(value, "mechanism %r has no retire status" % name)

    def test_one_clean_cycle_is_not_enough_to_prune(self):
        for name, value in self.hook_backed(self.status(cycle(1))).items():
            self.assertEqual("quiet 1 of 2 cycles (cycle 1)", value, name)

    def test_two_clean_cycles_make_a_prune_candidate(self):
        for name, value in self.status(cycle(1), cycle(2)).items():
            if "taxonomy" in value:
                continue
            self.assertIn("prune candidate", value, name)
            self.assertIn("cycles 1 and 2", value, name)

    def test_only_the_last_two_cycles_decide(self):
        blocked = cycle(1)
        blocked["hooks"]["per_hook"]["Stop"] = {"fires": 4, "blocks": 4, "decisions": {"block": 4}}
        status = self.status(blocked, cycle(2), cycle(3))
        self.assertIn("prune candidate", status["Stop hook: diff-scoped build and tests refuse the turn on red"])

    def test_a_cycle_in_which_the_hook_blocked_keeps_the_mechanism_in_force(self):
        fired = cycle(2)
        fired["hooks"]["per_hook"]["PreToolUse"] = {"fires": 9, "blocks": 2, "decisions": {"block": 2}}
        status = self.status(cycle(1), fired)
        self.assertEqual("in force: condition not met in cycle 2",
                         status["PreToolUse block (migrations, lint and format configs, screen baselines)"])

    def test_an_unread_hook_log_retires_nothing(self):
        silent = cycle(2, hooks={"measured": False, "corrupt_lines": 0, "sources": 0, "sources_absent": 1,
                                 "per_hook": {}})
        for name, value in self.hook_backed(self.status(cycle(1), silent)).items():
            self.assertEqual("not measurable: cycle 2's hook log was not read", value, name)

    def test_a_partly_read_hook_log_retires_nothing(self):
        """5 of 6 logs gone: the surviving log's zero blocks is a lower bound, not a measured zero."""
        partial = cycle(2)
        partial["hooks"].update(sources=1, sources_absent=5)
        for name, value in self.hook_backed(self.status(cycle(1), partial)).items():
            self.assertEqual("not measurable: cycle 2's hook log was only partly read (5 of 6 logs absent)",
                             value, name)

    def test_a_cycle_that_never_archived_its_absent_logs_decides_nothing(self):
        old = cycle(2)
        del old["hooks"]["sources_absent"]
        for name, value in self.hook_backed(self.status(cycle(1), old)).items():
            self.assertEqual("not measurable: cycle 2 did not archive how many hook logs were absent", value, name)

    def test_a_cycle_short_of_its_requested_runs_never_counts_as_quiet(self):
        """Cycle 2 saw 2 of 20 runs: its zero blocks is silence, so cycle 1 stands alone, not a prune candidate."""
        short = cycle(2, window={"runs": 2, "requested": 20})
        for name, value in self.hook_backed(self.status(cycle(1), short)).items():
            self.assertEqual("quiet 1 of 2 cycles (cycle 1)", value, name)

    def test_a_superseded_cycle_does_not_count_as_a_second_quiet_cycle(self):
        status = self.status(cycle(1, superseded_by=2), cycle(2))
        for name, value in self.hook_backed(status).items():
            self.assertEqual("quiet 1 of 2 cycles (cycle 2)", value, name)

    def test_a_superseded_cycle_does_not_hide_a_later_failure(self):
        fired = cycle(3)
        fired["hooks"]["per_hook"]["Stop"] = {"fires": 4, "blocks": 4, "decisions": {"block": 4}}
        status = self.status(cycle(1, superseded_by=2), cycle(2), fired)
        self.assertEqual("in force: condition not met in cycle 3",
                         status["Stop hook: diff-scoped build and tests refuse the turn on red"])

    def test_the_committed_page_reads_each_mechanism_by_independent_windows(self):
        """Cycle 2 supersedes cycle 1's transcription of overlapping runs, and read 3 of 6 hook logs."""
        status = self.status(*cycles_in(PAGE_TEXT)[:2])
        self.assertNotIn("prune candidate", "".join(status.values()))
        for name, value in self.hook_backed(status).items():
            self.assertEqual("not measurable: cycle 2's hook log was only partly read (3 of 6 logs absent)",
                             value, name)
        self.assertEqual("quiet 1 of 2 cycles (cycle 2)", status["AGENTS.md cut to a table of contents"])

    def test_a_formatter_that_never_ran_is_unexercised_not_quiet(self):
        """skip and warn:tool-missing return no violations because nothing looked."""
        idle = cycle(2)
        idle["hooks"]["per_hook"]["PostToolUse"] = {"fires": 28, "blocks": 0,
                                                    "decisions": {"skip": 15, "warn": 13}}
        value = self.status(cycle(1), idle)["PostToolUse eslint --fix / dotnet format on the touched file"]
        self.assertIn("not measurable", value)
        self.assertIn("never ran the formatter in 28 fires", value)

    def test_violations_returned_keep_the_formatter_mechanism_in_force(self):
        dirty = cycle(2)
        dirty["hooks"]["per_hook"]["PostToolUse"] = {"fires": 6, "blocks": 0,
                                                     "decisions": {"violations": 1, "fixed-clean": 5}}
        self.assertEqual("in force: condition not met in cycle 2",
                         self.status(cycle(1), dirty)["PostToolUse eslint --fix / dotnet format on the touched file"])

    def test_harness_load_and_rising_rounds_each_keep_agents_md_in_force(self):
        name = "AGENTS.md cut to a table of contents"
        loaded = cycle(2, findings_by_owner=dict(cycle(2)["findings_by_owner"], harness_load=1))
        self.assertEqual("in force: condition not met in cycle 2", self.status(cycle(1), loaded)[name])
        rising = cycle(2, review_rounds={"mean": 2.4, "max": 3})
        self.assertEqual("in force: condition not met in cycle 2", self.status(cycle(1), rising)[name])
        self.assertIn("prune candidate", self.status(cycle(1), cycle(2, review_rounds={"mean": 1.1, "max": 2}))[name])

    def test_a_field_the_cycle_never_archived_decides_nothing(self):
        name = "AGENTS.md cut to a table of contents"
        self.assertEqual("not measurable: cycle 2 did not archive its review rounds",
                         self.status(cycle(1), cycle(2, review_rounds=None))[name])

    def test_class_conditions_read_the_class_the_script_emits(self):
        """Money and warning defects are correctness and style findings: both conditions are measurable."""
        pairs = (("Path-scoped .claude/rules files", "correctness"),
                 ("Warnings-as-errors backend build", "style"))
        for name, cls in pairs:
            self.assertIn("prune candidate", self.status(cycle(1), cycle(2))[name])
            recurring = cycle(2, recurrence_by_class=dict(cycle(2)["recurrence_by_class"], **{cls: 2}))
            self.assertEqual("in force: condition not met in cycle 2", self.status(cycle(1), recurring)[name])
            unarchived = cycle(2, recurrence_by_class=None)
            self.assertEqual("not measurable: cycle 2 did not archive recurrence per class",
                             self.status(cycle(1), unarchived)[name])

    def test_an_empty_history_decides_nothing_and_still_renders(self):
        elements = self.render(history_of(PAGE_TEXT))
        for value in {r[0]: r[-1] for r in rows(elements["mechs"])[1:]}.values():
            self.assertEqual("no cycle archived yet", value)
        self.assertIn("no cycle archived yet", elements["cycles"].lower())


class CycleTable(NodeRender):
    """The history table itself: one row per archived cycle, with the gaps named."""

    def table(self, *records):
        return rows(self.render(history_of(PAGE_TEXT, *records))["cycles"])

    def test_each_archived_cycle_renders_a_row(self):
        table = self.table(cycle(1), cycle(2))
        self.assertEqual(["1", "2"], [r[0] for r in table[1:]])
        self.assertEqual(["2026-12-01", "2026-12-02"], [r[1] for r in table[1:]])
        self.assertEqual(["20", "20"], [r[2] for r in table[1:]])
        self.assertEqual(["19", "19"], [r[8] for r in table[1:]], "hook fires sum the cycle's hooks")

    def test_an_unarchived_field_is_named_never_shown_as_zero(self):
        row = self.table(cycle(1, review_rounds=None, rebase_conflicts=None))[1]
        self.assertIn("not archived", row)
        self.assertEqual(2, row.count("not archived"), "rounds and rebase conflicts both show the gap")

    def test_a_cycle_whose_log_was_unread_says_so_instead_of_zero_fires(self):
        row = self.table(cycle(1, hooks={"measured": False, "corrupt_lines": 0, "sources": 0,
                                         "sources_absent": 1, "per_hook": {}}))[1]
        self.assertEqual("log not read", row[8])
        self.assertEqual("log not read", row[9])

    def test_the_history_renders_even_with_no_summary_embedded(self):
        page = attribution.EMBED_RE.sub(lambda m: m.group(1) + "{}" + m.group(2),
                                        history_of(PAGE_TEXT, cycle(1)), count=1)
        elements = self.render(page)
        self.assertIn("no summary embedded yet", elements["window"].lower())
        self.assertIn("2026-12-01", elements["cycles"], "the archived record does not need the summary")

    def test_cycle_values_never_reach_innerhtml_unescaped(self):
        poison = '</td><img src=x onerror=alert(1)>'
        rendered = "".join(self.render(history_of(PAGE_TEXT, cycle(1, note=poison, date=poison))).values())
        self.assertNotIn("<img", rendered, "a cycle value opened a tag")
        self.assertIn("&lt;img", rendered, "the value must still be shown, escaped")


class CommittedPage(unittest.TestCase):
    def test_the_committed_page_round_trips_through_archive_cycle(self):
        """The script finds its one history block in the page it ships with and extends it."""
        summary = {"runs": [], "window": {"runs": 0, "requested": 20}, "findings_total": 0,
                   "findings_by_owner": {}, "recurrence_by_class": {},
                   "review_rounds": {"mean": 0, "max": 0}, "rebase_conflicts": 0,
                   "hooks": {"measured": False, "corrupt_lines": 0, "sources": [], "per_hook": {}}}
        archived = attribution.archive_cycle(PAGE_TEXT, summary, "round trip")
        self.assertIsNotNone(archived)
        before, after = cycles_in(PAGE_TEXT), cycles_in(archived)
        self.assertEqual(before, after[:len(before)])
        self.assertEqual(before[-1]["cycle"] + 1, after[-1]["cycle"])


if __name__ == "__main__":
    unittest.main()
