"""An --embed-into run that records no cycle has to say so.

`test_scorecard_cycles.py` covers what --archive-cycle writes. These are the two cases on the other
side of that flag, which decide whether a cycle survives at all: the scorecard's summary block is
overwritten by every embed, and only the cycle history can be read by a later cycle. Cycle 1 of
docs/harness/scorecard.html was embedded without --archive-cycle and had to be hand-transcribed from
an issue comment that truncated its review rounds and recurrence per class away. Nothing in the run
said anything was lost — the page looked refreshed.

Blocked case: embed without --archive-cycle warns on stderr and leaves the history untouched.
Allowed case: embed with --archive-cycle is silent and appends exactly one cycle.

These imports resolve because run.sh discovers from this directory, which puts it on sys.path.

Run: tests/harness/run.sh
"""
import contextlib
import io
import json
import os
import unittest

from test_attribution import Fixture, attribution

PAGE = ('<p>before</p><script type="application/json" id="summary">{}</script>'
        '<script>/* cycles:begin */\nconst CYCLES = [];\n/* cycles:end */</script><p>after</p>')


class ArchiveGuard(Fixture):
    def setUp(self):
        super().setUp()
        self.page = os.path.join(self.tmp.name, "scorecard.html")
        self.write(PAGE)

    def write(self, body):
        with open(self.page, "w", encoding="utf-8") as fh:
            fh.write(body)

    def embed(self, *extra):
        """(exit code, stderr, page text) for one --embed-into run over the three-run fixture."""
        err = io.StringIO()
        with contextlib.redirect_stderr(err):
            rc = attribution.main(["--window", "3", "--state-dir", self.state, "--hooks-log", self.hooks,
                                   "--out", os.path.join(self.tmp.name, "o.json"),
                                   "--embed-into", self.page] + list(extra))
        with open(self.page, encoding="utf-8") as fh:
            return rc, err.getvalue(), fh.read()

    def cycles(self, body):
        match = attribution.CYCLES_RE.search(body)
        self.assertIsNotNone(match, "the run must leave the cycle sentinels in place")
        return json.loads(match.group(2).replace("<\\/", "</"))

    def test_embed_without_archive_warns_and_records_no_cycle(self):
        rc, err, body = self.embed()
        self.assertEqual(0, rc, "a reading that records nothing is still a successful reading")
        self.assertIn("--archive-cycle", err, "the warning must name the flag that records a cycle")
        self.assertIn(self.page, err)
        self.assertEqual([], self.cycles(body), "the history is written by --archive-cycle alone")
        # The refresh itself still happened: the warning is about the record, not the render.
        self.assertIn('"requested": 3', body)

    def test_embed_with_archive_is_silent_and_appends_one_cycle(self):
        rc, err, body = self.embed("--archive-cycle", "--cycle-note", "guard fixture")
        self.assertEqual(0, rc)
        self.assertEqual("", err, "an archived cycle is the expected path and says nothing")
        (record,) = self.cycles(body)
        self.assertEqual(1, record["cycle"])
        self.assertEqual("guard fixture", record["note"])

    def test_an_unparseable_history_fails_before_writing(self):
        """A hand-edited history that is no longer JSON is an error, not a silent refresh."""
        body = PAGE.replace("const CYCLES = [];", "const CYCLES = [/* dropped a brace */];")
        self.write(body)
        rc, err, after = self.embed("--archive-cycle")
        self.assertEqual(2, rc)
        self.assertIn("cycle history", err)
        self.assertEqual(body, after, "a half-written scorecard is worse than none")

    def test_a_run_with_no_embed_target_warns_about_nothing(self):
        err, out = io.StringIO(), io.StringIO()
        with contextlib.redirect_stderr(err), contextlib.redirect_stdout(out):
            rc = attribution.main(["--window", "3", "--state-dir", self.state, "--hooks-log", self.hooks])
        self.assertEqual(0, rc)
        self.assertEqual("", err.getvalue(), "the guard is about the page, not about every reading")
        self.assertEqual(3, json.loads(out.getvalue())["window"]["runs"])


if __name__ == "__main__":
    unittest.main()
