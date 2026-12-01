"""Tests for docs/harness/scorecard.html — the outer-loop scorecard page (issue #1472, acceptance 2).

The page is a pure render: given the JSON block `scripts/harness/attribution.py --embed-into` writes, it
must show the window next to the 95-run baseline from the vault source
`2026-11-16-finance-sentry-review-attribution` — mechanisms in force with their incident and retire
condition and their fires, recurrence per defect class, review rounds per run, and prunes.

Allowed case: the committed page renders every section from its embedded summary, and a window whose
hook log was read shows fires and blocks per mechanism (0 fires included — a measured zero is a real
prune signal).

Blocked case: a window whose hook log was never read must render "not measured", never 0 fires. Every
retire condition on the page reads "no fires for two consecutive cycles", so an unmeasured cycle that
renders as 0 retires a mechanism that is in fact working. Also blocked: a summary value reaching
innerHTML unescaped (the CodeQL alert on PR #1477), and an empty summary throwing instead of warning.

Not covered here: acceptance 3 (the first real 20-run window attached to the issue) needs the live
`~/.no-mistakes` state and is an ops step, not a repo behaviour.

Run: tests/harness/run.sh   — the render cases need `node` on PATH (frontend-ci provides it).
"""
import copy
import html as html_mod
import importlib.util
import json
import os
import re
import shutil
import subprocess
import tempfile
import unittest

REPO = os.path.realpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
PAGE = os.path.join(REPO, "docs", "harness", "scorecard.html")
DOM = os.path.join(os.path.dirname(os.path.abspath(__file__)), "scorecard_dom.js")
VAULT_SOURCE = "2026-11-16-finance-sentry-review-attribution"

spec = importlib.util.spec_from_file_location(
    "attribution", os.path.join(REPO, "scripts", "harness", "attribution.py"))
attribution = importlib.util.module_from_spec(spec)
spec.loader.exec_module(attribution)

with open(PAGE, encoding="utf-8") as _fh:
    PAGE_TEXT = _fh.read()

TILE_RE = re.compile(r"<b>(.*?)</b>\s*<span>(.*?)</span>", re.S)
CELL_RE = re.compile(r"<t[hd][^>]*>(.*?)</t[hd]>", re.S)
TAG_RE = re.compile(r"<[^>]+>")


def text(fragment):
    return html_mod.unescape(TAG_RE.sub("", fragment)).strip()


def tiles(chunk):
    """{tile label (lowercased): tile value} for the stat tiles in a rendered chunk."""
    return {text(label).lower(): text(value) for value, label in TILE_RE.findall(chunk)}


def rows(chunk):
    """[[cell text, ...], ...] for a rendered table, header row included."""
    return [[text(c) for c in CELL_RE.findall(tr)] for tr in chunk.split("<tr>") if CELL_RE.search(tr)]


def measured_hooks(**over):
    hooks = {
        "per_hook": {
            "PreToolUse": {"fires": 7, "blocks": 2, "decisions": {"allow": 5, "block": 2}},
            "PostToolUse": {"fires": 5, "blocks": 0, "decisions": {"fixed-clean": 5}},
            "Stop": {"fires": 3, "blocks": 1, "decisions": {"allow": 2, "block": 1}},
        },
        "total_fires": 15,
        "total_blocks": 3,
        "corrupt_lines": 0,
        "measured": True,
        "sources": [{"path": ".claude/hooks.log.jsonl", "present": True, "lines": 15}],
    }
    hooks.update(over)
    return hooks


def unmeasured_hooks():
    """What the script reports for a cycle whose hook log was absent or never requested."""
    return measured_hooks(per_hook={}, total_fires=0, total_blocks=0, measured=False,
                          sources=[{"path": ".claude/hooks.log.jsonl", "present": False, "lines": 0}])


def summary_fixture(**over):
    summary = {
        "schema": attribution.SCHEMA_VERSION,
        "window": {"runs": 2, "requested": 2, "since_ts": 1794957137, "first_run": "R1", "last_run": "R2"},
        "findings_by_owner": {"disposition": 3, "gate_error": 2, "decomposition": 1, "harness_load": 0},
        "findings_total": 6,
        "owner_by_class": {"disposition": {"correctness": 3}, "gate_error": {"docs": 2},
                           "decomposition": {"scope": 1}, "harness_load": {}},
        "recurrence_by_class": {c: {"findings": 0, "runs": 0, "recurring": False}
                                for c in attribution.CLASSES},
        "review_rounds": {"per_run": {"R1": 2, "R2": 1}, "mean": 1.5, "max": 2},
        "rebase_conflicts": 4,
        "pushes": 2,
        "hooks": measured_hooks(),
        "runs": [
            {"run": "R1", "branch": "fm/one", "status": "completed", "created_at": 1794957137,
             "review_rounds": 2, "fix_rounds": 1, "findings": 5, "rebase_conflicts": 4, "pushes": 1},
            {"run": "R2", "branch": "fm/two", "status": "completed", "created_at": 1794959671,
             "review_rounds": 1, "fix_rounds": 0, "findings": 1, "rebase_conflicts": 0, "pushes": 1},
        ],
        "warnings": [],
    }
    summary["recurrence_by_class"]["correctness"] = {"findings": 3, "runs": 2, "recurring": True}
    summary["recurrence_by_class"]["docs"] = {"findings": 2, "runs": 1, "recurring": False}
    summary.update(copy.deepcopy(over))
    return summary


class PageSource(unittest.TestCase):
    """Acceptance 2, statically: one file, one fixed path, the baseline it is read against."""

    def test_page_is_one_self_contained_file_at_the_fixed_path(self):
        self.assertTrue(os.path.isfile(PAGE), "docs/harness/scorecard.html must travel with the repo")
        self.assertEqual([], re.findall(r"\b(?:src|href)\s*=", PAGE_TEXT),
                         "the scorecard is one file: no external asset may be referenced")
        self.assertEqual(1, len(re.findall(r'<script type="application/json" id="summary">', PAGE_TEXT)),
                         "exactly one embed block, so --embed-into has one target each cycle")

    def test_page_names_the_vault_baseline_source_and_its_95_runs(self):
        self.assertIn(VAULT_SOURCE, PAGE_TEXT)
        self.assertRegex(PAGE_TEXT, r"runs:\s*95\b")

    def test_embedded_block_is_the_shape_attribution_writes(self):
        block = attribution.EMBED_RE.search(PAGE_TEXT)
        self.assertIsNotNone(block, "attribution.py --embed-into must find its block")
        embedded = json.loads(re.sub(r"<\\/", "</", block.group(0).split(">", 1)[1].rsplit("<", 1)[0]))
        self.assertEqual(attribution.SCHEMA_VERSION, embedded["schema"])
        for key in ("window", "findings_by_owner", "recurrence_by_class", "review_rounds",
                    "rebase_conflicts", "hooks", "runs"):
            self.assertIn(key, embedded)

    def test_page_documents_the_refresh_command_with_the_hook_log(self):
        self.assertIn("scripts/harness/attribution.py", PAGE_TEXT)
        self.assertIn(".claude/hooks.log.jsonl", PAGE_TEXT)


class Rendered(unittest.TestCase):
    """Acceptance 2, by executing the page's own scripts over a summary."""

    @classmethod
    def setUpClass(cls):
        if not shutil.which("node"):
            raise unittest.SkipTest("node is required to execute the scorecard's render")

    def render(self, summary=None, page_text=None):
        page_text = PAGE_TEXT if page_text is None else page_text
        if summary is not None:
            payload = json.dumps(summary, indent=2, sort_keys=True).replace("</", "<\\/")
            page_text = attribution.EMBED_RE.sub(
                lambda m: m.group(1) + "\n" + payload + "\n" + m.group(2), page_text, count=1)
        with tempfile.TemporaryDirectory() as tmp:
            path = os.path.join(tmp, "page.html")
            with open(path, "w", encoding="utf-8") as fh:
                fh.write(page_text)
            proc = subprocess.run(["node", DOM, path], capture_output=True, text=True, timeout=60)
        self.assertEqual(0, proc.returncode, proc.stderr)
        out = json.loads(proc.stdout)
        self.assertEqual([], out["errors"], "the page must render without throwing")
        return out["elements"]

    def mechanisms(self, elements):
        """{mechanism name: [incident, retire, fires, blocks]} from the rendered mechanisms table."""
        table = rows(elements["mechs"])
        self.assertGreater(len(table), 1, "mechanisms in force must render as rows")
        return {r[0]: [r[2], r[3], r[4], r[5]] for r in table[1:]}

    def test_committed_page_renders_every_section(self):
        elements = self.render()
        for section in ("window", "owners", "classes", "rounds", "mechs", "prunes", "misc"):
            self.assertTrue(elements[section].strip(), "section #%s rendered empty" % section)

    def test_owner_classes_render_beside_the_baseline(self):
        table = rows(self.render(summary_fixture())["owners"])
        self.assertIn("baseline (95 runs)", [c.lower() for c in table[0]])
        self.assertEqual(list(attribution.OWNERS), [r[0] for r in table[1:]])
        self.assertEqual(["3", "2", "1", "0"], [r[1] for r in table[1:]])

    def test_recurrence_per_class_renders_with_the_recurring_flag(self):
        table = rows(self.render(summary_fixture())["classes"])
        by_class = {r[0]: r[1:] for r in table[1:]}
        self.assertEqual(set(attribution.CLASSES), set(by_class))
        self.assertEqual(["3", "2", "yes"], by_class["correctness"][:3])
        self.assertEqual(["2", "1", "no"], by_class["docs"][:3])

    def test_review_rounds_render_per_run(self):
        table = rows(self.render(summary_fixture())["rounds"])
        self.assertEqual(["R1", "R2"], [r[0] for r in table[1:]])
        self.assertEqual(["2", "1"], [r[3] for r in table[1:]])

    def test_every_mechanism_carries_an_incident_and_a_retire_condition(self):
        for name, (incident, retire, _f, _b) in self.mechanisms(self.render(summary_fixture())).items():
            self.assertTrue(incident, "mechanism %r has no incident" % name)
            self.assertTrue(retire, "mechanism %r has no retire condition" % name)

    def test_hook_backed_mechanisms_show_the_fires_of_their_hook(self):
        mechs = self.mechanisms(self.render(summary_fixture()))
        shown = {(fires, blocks) for _i, _r, fires, blocks in mechs.values() if not fires.startswith("n/a")}
        self.assertEqual({("7", "2"), ("5", "0"), ("3", "1")}, shown,
                         "every hook named by a mechanism must join the summary's per_hook counts")

    def test_prunes_render_as_their_own_section(self):
        table = rows(self.render(summary_fixture())["prunes"])
        self.assertEqual(["mechanism", "removed in", "why"], [c.lower() for c in table[0]])
        self.assertGreater(len(table), 1)

    def test_incomplete_window_is_called_out_against_the_baseline(self):
        elements = self.render(summary_fixture(window={"runs": 4, "requested": 20, "since_ts": 1,
                                                       "first_run": "R1", "last_run": "R2"}))
        self.assertIn("4 of 20", elements["window"])
        self.assertIn("window incomplete", elements["window"].lower())

    def test_summary_values_never_reach_innerhtml_unescaped(self):
        poison = '</td><img src=x onerror=alert(1)>'
        summary = summary_fixture(warnings=[{"source": poison, "problem": poison}])
        summary["runs"][0]["branch"] = poison
        rendered = "".join(self.render(summary).values())
        self.assertNotIn("<img", rendered, "a summary value opened a tag")
        self.assertNotIn(poison, rendered, "a summary value reached innerHTML verbatim")
        self.assertIn("&lt;img", rendered, "the value must still be shown, escaped")

    def test_empty_summary_renders_a_notice_instead_of_throwing(self):
        elements = self.render({})
        self.assertIn("no summary embedded yet", elements["window"].lower())

    def test_measured_zero_fires_renders_as_zero(self):
        """A read hook log with no fires is a real prune signal and must show the number."""
        hooks = measured_hooks(per_hook={"PreToolUse": {"fires": 0, "blocks": 0, "decisions": {}}},
                               total_fires=0, total_blocks=0)
        elements = self.render(summary_fixture(hooks=hooks))
        self.assertEqual("0", tiles(elements["window"])["hook fires"])
        self.assertNotIn("not measured", "".join(elements.values()).lower())

    def test_unmeasured_hooks_render_as_not_measured_never_as_zero_fires(self):
        """A cycle that never read a hook log must not look like a cycle in which nothing fired."""
        measured = self.mechanisms(self.render(summary_fixture()))
        hook_backed = [n for n, (_i, _r, fires, _b) in measured.items() if not fires.startswith("n/a")]
        self.assertTrue(hook_backed)

        elements = self.render(summary_fixture(hooks=unmeasured_hooks()))
        window = tiles(elements["window"])
        self.assertEqual("not measured", window["hook fires"].lower())
        self.assertEqual("not measured", window["hook blocks"].lower())

        unmeasured = self.mechanisms(elements)
        for name in hook_backed:
            self.assertEqual("not measured", unmeasured[name][2].lower(),
                             "mechanism %r would be retired on an unmeasured cycle" % name)
            self.assertEqual("not measured", unmeasured[name][3].lower())
        self.assertIn("not measured", elements["misc"].lower(),
                      "the page must say which hook-log source was missing")


if __name__ == "__main__":
    unittest.main()
