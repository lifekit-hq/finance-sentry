"""The judgement half of the outer loop: the retro packet and the cycle-decision check.

Allowed case: the packet groups a window's findings by defect class with their text, and a cycle whose
every class has a complete decision passes.
Blocked case: the packet never lands in the repo or in the summary, and a class with no decision, an
incomplete one, or a mechanism of the wrong kind for its class fails and is named.

Run: tests/harness/run.sh
"""
import importlib.util
import json
import os
import tempfile
import unittest

from test_attribution import Fixture, REPO, attribution

spec = importlib.util.spec_from_file_location(
    "check_cycle_decisions", os.path.join(REPO, "scripts", "harness", "check_cycle_decisions.py"))
check = importlib.util.module_from_spec(spec)
spec.loader.exec_module(check)


class RetroPacket(Fixture):
    def packet(self):
        detail = []
        args = type("A", (), dict(window=3, since_ts=None, repo_match="finance-sentry",
                                  state_dir=self.state, hooks_log=[self.hooks]))()
        summary = attribution.build(args, detail)
        return summary, detail, attribution.retro_packet(summary, detail)

    def test_findings_are_grouped_by_class_with_their_text(self):
        _, _, text = self.packet()
        # docs: f4 (run B) and f5 (run C) = 2 findings in 2 runs; correctness: f1 (A, once) and f2, f3.
        self.assertIn("## docs: 2 findings in 2 of 3 runs (recurring)", text)
        self.assertIn("## correctness: 2 findings in 1 of 3 runs (seen once, watch)", text)
        self.assertIn("Stale prose in money-semantics.md after the change", text)
        self.assertIn("run B, f4: harness_load", text)
        self.assertLess(text.index("## docs:"), text.index("## correctness:"), "recurring classes come first")
        self.assertIn("No findings in: ", text)

    def test_the_summary_still_carries_no_finding_text(self):
        summary, detail, _ = self.packet()
        self.assertTrue(detail)
        self.assertNotIn("Poisoned tracker", json.dumps(summary))

    def test_an_unmeasured_hook_log_is_not_reported_as_zero(self):
        absent = os.path.join(self.tmp.name, "absent.jsonl")
        args = type("A", (), dict(window=3, since_ts=None, repo_match="finance-sentry",
                                  state_dir=self.state, hooks_log=[absent]))()
        detail = []
        text = attribution.retro_packet(attribution.build(args, detail), detail)
        self.assertIn("Hooks: not measured", text)

    def test_retro_out_writes_the_packet_outside_the_repo(self):
        out = os.path.join(self.tmp.name, "packet.md")
        rc = attribution.main(["--window", "3", "--state-dir", self.state, "--hooks-log", self.hooks,
                               "--out", os.path.join(self.tmp.name, "o.json"), "--retro-out", out])
        self.assertEqual(0, rc)
        with open(out, encoding="utf-8") as fh:
            self.assertIn("# Retro packet: 3 no-mistakes runs, A to C", fh.read())

    def test_retro_out_inside_the_repo_is_refused_before_anything_is_written(self):
        inside = os.path.join(REPO, "retro-packet-test.md")
        rc = attribution.main(["--window", "3", "--state-dir", self.state, "--hooks-log", self.hooks,
                               "--out", os.path.join(self.tmp.name, "o.json"), "--retro-out", inside])
        self.assertEqual(2, rc)
        self.assertFalse(os.path.exists(inside))
        self.assertFalse(os.path.exists(os.path.join(self.tmp.name, "o.json")))

    def test_retro_out_is_refused_when_the_repo_is_reached_through_a_symlink(self):
        link = os.path.join(self.tmp.name, "repo-link")
        os.symlink(REPO, link)
        inside = os.path.join(REPO, "retro-packet-symlink-test.md")
        saved = attribution.REPO_ROOT
        attribution.REPO_ROOT = link
        try:
            rc = attribution.main(["--window", "3", "--state-dir", self.state, "--hooks-log", self.hooks,
                                   "--out", os.path.join(self.tmp.name, "o.json"), "--retro-out", inside])
        finally:
            attribution.REPO_ROOT = saved
        self.assertEqual(2, rc)
        self.assertFalse(os.path.exists(inside))


def cycle(n=3, **over):
    record = {"cycle": n, "window": {"runs": 20, "requested": 20},
              "recurrence_by_class": {"docs": 9, "correctness": 2, "style": 0}}
    record.update(over)
    return record


MECH = {"outcome": "mechanism", "kind": "check", "mechanical": True, "issue": "#1600",
        "decide": "fs-1600", "rows": ["M7", "M10"]}


def decided(**classes):
    return {"cycles": {"3": {"classes": classes}}}


class CycleDecisions(unittest.TestCase):
    def test_every_class_with_findings_decided_passes(self):
        d = decided(docs=MECH, correctness={"outcome": "watch", "runs": 1, "why": "one run"})
        self.assertEqual([], check.problems([cycle()], d, 3))

    def test_an_undecided_class_is_named_and_a_zero_class_is_not_asked_for(self):
        found = check.problems([cycle()], decided(docs=MECH), 3)
        self.assertEqual(1, len(found), found)
        self.assertIn("class correctness had 2 findings and has no decision", found[0])

    def test_a_class_may_hold_a_list_and_each_entry_is_checked(self):
        std = dict(MECH, kind="standard", mechanical=False, issue="#1601")
        self.assertEqual([], check.problems([cycle()], decided(docs=[MECH, std], correctness=MECH), 3))
        found = check.problems([cycle()], decided(docs=[MECH, dict(std, rows=["M7"])], correctness=MECH), 3)
        self.assertEqual(1, len(found), found)
        self.assertEqual([], [x for x in check.problems([cycle()], decided(docs=[], correctness=MECH), 3)
                              if "no decision" not in x])

    def test_a_decision_for_a_class_the_cycle_does_not_have_fails(self):
        d = decided(docs=MECH, correctness=MECH, style=MECH)
        self.assertIn("decision for class style", check.problems([cycle()], d, 3)[0])

    def test_a_mechanism_needs_its_issue_decide_record_and_both_rows(self):
        bare = {"outcome": "mechanism", "kind": "check", "mechanical": True, "rows": ["M7"]}
        found = " | ".join(check.problems([cycle()], decided(docs=bare, correctness=MECH), 3))
        self.assertIn("needs the issue", found)
        self.assertIn("decide record", found)
        self.assertIn("must include M10", found)

    def test_a_mechanical_class_cannot_take_a_standard_and_judgement_cannot_take_a_check(self):
        std = dict(MECH, kind="standard")
        found = check.problems([cycle()], decided(docs=std, correctness=dict(MECH, mechanical=False)), 3)
        self.assertEqual(2, len(found), found)
        joined = " | ".join(found)
        self.assertIn("class docs: a mechanical class gets a deterministic check", joined)
        self.assertIn("class correctness: a check cannot stand in for a judgement call", joined)

    def test_a_fleet_rule_goes_to_the_owner_not_through_decide(self):
        rule = {"outcome": "mechanism", "kind": "fleet-rule", "mechanical": False, "issue": "#1601",
                "owner_call": "call-7"}
        self.assertEqual([], check.problems([cycle()], decided(docs=rule, correctness=MECH), 3))
        filed = dict(rule, decide="fs-1601", rows=["M7", "M10"])
        self.assertIn("freeze", check.problems([cycle()], decided(docs=filed, correctness=MECH), 3)[0])

    def test_a_class_seen_in_two_runs_is_not_a_watch(self):
        d = decided(docs=MECH, correctness={"outcome": "watch", "runs": 2, "why": "twice"})
        self.assertIn("becomes a mechanism, not a watch", check.problems([cycle()], d, 3)[0])

    def test_a_prune_names_what_it_removes_why_and_its_issue(self):
        d = decided(docs=MECH, correctness={"outcome": "prune", "what": "x"})
        found = " | ".join(check.problems([cycle()], d, 3))
        self.assertIn("prune needs why", found)
        self.assertIn("prune needs the issue", found)
        ok = {"outcome": "prune", "what": "x", "why": "quiet twice", "issue": "#1602"}
        self.assertEqual([], check.problems([cycle()], decided(docs=MECH, correctness=ok), 3))

    def test_a_cycle_that_does_not_count_cannot_be_decided(self):
        short = cycle(window={"runs": 12, "requested": 20})
        self.assertIn("not an archived cycle that counts", check.problems([short], {}, 3)[0])
        self.assertIn("not an archived cycle that counts", check.problems([cycle(superseded_by=4)], {}, 3)[0])
        self.assertIn("did not archive recurrence", check.problems([cycle(recurrence_by_class=None)], {}, 3)[0])

    def test_the_default_cycle_is_the_latest_one_that_counts(self):
        cycles = [cycle(2), cycle(3), cycle(4, window={"runs": 5, "requested": 20})]
        self.assertIn("cycle 3:", check.problems(cycles, {})[0])

    def test_the_committed_page_and_decisions_file_parse(self):
        with open(check.PAGE, encoding="utf-8") as fh:
            self.assertTrue(check.load_cycles(fh.read()))
        with open(check.DECISIONS, encoding="utf-8") as fh:
            self.assertIsInstance(json.load(fh)["cycles"], dict)

    def test_main_exits_1_on_a_gap_and_0_when_complete(self):
        with tempfile.TemporaryDirectory() as tmp:
            page = os.path.join(tmp, "p.html")
            with open(page, "w") as fh:
                fh.write("/* cycles:begin */\nconst CYCLES = %s;\n/* cycles:end */" % json.dumps([cycle()]))
            path = os.path.join(tmp, "d.json")
            for body, rc in ((decided(docs=MECH), 1),
                             (decided(docs=MECH, correctness=MECH), 0)):
                with open(path, "w") as fh:
                    json.dump(body, fh)
                self.assertEqual(rc, check.main(["--page", page, "--decisions", path, "--cycle", "3"]))
            self.assertEqual(2, check.main(["--page", page, "--decisions", os.path.join(tmp, "none.json")]))


if __name__ == "__main__":
    unittest.main()
