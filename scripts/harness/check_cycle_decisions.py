#!/usr/bin/env python3
"""Checks that every defect class an archived scorecard cycle found has a recorded decision.

The outer loop closes when each class with findings in a cycle maps to a mechanism issue or a documented
prune (docs/harness/retro-cycle.md). The cycle history in the scorecard says which classes had findings;
docs/harness/cycle-decisions.json says what was decided for each. This reads both and names every gap.
It is run by whoever closes a cycle, not by CI: a cycle is archived before it is decided, and CI would
sit red between the two.

Usage: check_cycle_decisions.py [--cycle N] [--page PATH] [--decisions PATH]
       (default cycle: the latest one that counts, as the scorecard's retire status counts it)
Exits 1 and names each problem; reads files only.
"""
import argparse
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import attribution  # noqa: E402  (the one place that knows the cycle-history block)

REPO = os.path.dirname(os.path.dirname(HERE))
PAGE = os.path.join(REPO, "docs", "harness", "scorecard.html")
DECISIONS = os.path.join(REPO, "docs", "harness", "cycle-decisions.json")
KINDS = ("check", "standard", "pointer", "fleet-rule")
JUDGEMENT_KINDS = ("standard", "pointer", "fleet-rule")  # a judgement class may not claim a deterministic check
ROWS = {"M7", "M10"}  # fix the class (M7), one home per fact (M10): the rows every decide filing rests on
ISSUE = re.compile(r"^(#\d+|https://github\.com/[\w.-]+/[\w.-]+/issues/\d+)$")
SEEN_TWICE = 2  # the harness plan: a class seen twice becomes a mechanism


def load_cycles(page_text):
    m = attribution.CYCLES_RE.search(page_text)
    if not m:
        raise ValueError("no cycle history block in the scorecard")
    return json.loads(m.group(2))


def counts(cycle):
    """Cycles that can be decided: not superseded by a later reading, and a full window."""
    w = cycle.get("window") or {}
    return not cycle.get("superseded_by") and w.get("runs") is not None and w["runs"] >= (w.get("requested") or 0)


def problems(cycles, decisions, number=None):
    live = [c for c in cycles if counts(c)]
    if number is None:
        if not live:
            return ["no archived cycle counts yet (all are superseded or short)"]
        number = live[-1]["cycle"]
    cycle = next((c for c in live if c.get("cycle") == number), None)
    if cycle is None:
        return ["cycle %s is not an archived cycle that counts (missing, superseded or short window)" % number]
    recurrence = cycle.get("recurrence_by_class")
    if not isinstance(recurrence, dict):
        return ["cycle %s did not archive recurrence per class, so its classes cannot be listed" % number]
    entries = ((decisions.get("cycles") or {}).get(str(number)) or {}).get("classes") or {}
    found = []
    with_findings = sorted(c for c, n in recurrence.items() if n)
    for cls in with_findings:
        entry = entries.get(cls)
        # One class can need two mechanisms of different kinds (a count a test pins, a spec a pointer
        # names), so a class holds one entry or a list of them.
        listed = entry if isinstance(entry, list) else [entry]
        if not [e for e in listed if isinstance(e, dict)]:
            found.append("cycle %s: class %s had %d findings and has no decision" % (number, cls, recurrence[cls]))
            continue
        for e in listed:
            found += ["cycle %s, class %s: %s" % (number, cls, p) for p in entry_problems(e)]
    for cls in sorted(set(entries) - set(with_findings)):
        found.append("cycle %s: decision for class %s, which had no findings in the cycle" % (number, cls))
    return found


def entry_problems(e):
    if not isinstance(e, dict):
        return ["a decision is an object"]
    outcome = e.get("outcome")
    if outcome == "mechanism":
        return mechanism_problems(e)
    if outcome == "prune":
        return [("prune needs %s" % k) for k in ("what", "why") if not e.get(k)] + (
            [] if ISSUE.match(str(e.get("issue") or "")) else ["prune needs the issue that removes it (#N or URL)"])
    if outcome == "watch":
        runs = e.get("runs")
        found = [] if e.get("why") else ["watch needs why"]
        if not isinstance(runs, int) or isinstance(runs, bool):
            found.append("watch needs runs, the number of runs the class was seen in")
        elif runs >= SEEN_TWICE:
            found.append("a class seen in %d runs becomes a mechanism, not a watch" % runs)
        return found
    return ["outcome must be mechanism, prune or watch, not %r" % (outcome,)]


def mechanism_problems(e):
    found, kind = [], e.get("kind")
    if not ISSUE.match(str(e.get("issue") or "")):
        found.append("mechanism needs the issue that builds it (#N or URL)")
    if kind not in KINDS:
        return found + ["kind must be one of %s, not %r" % (", ".join(KINDS), kind)]
    mechanical = e.get("mechanical")
    if not isinstance(mechanical, bool):
        found.append("mechanical must be true or false: retro classifies the violation first")
    elif mechanical and kind not in ("check", "fleet-rule"):
        found.append("a mechanical class gets a deterministic check, not %s" % kind)
    elif not mechanical and kind not in JUDGEMENT_KINDS:
        found.append("a check cannot stand in for a judgement call; use standard or pointer")
    if kind == "fleet-rule":
        found += [] if e.get("owner_call") else ["a fleet-wide rule goes to the owner: name owner_call"]
        if e.get("decide"):
            found.append("a fleet-wide rule is not decided by decide (2026-11-01 rule-book freeze)")
    else:
        found += [] if e.get("decide") else ["name the fleet-policy decide record that filed it"]
        missing = ROWS - set(e.get("rows") or [])
        if missing:
            found.append("decide rows must include %s" % ", ".join(sorted(missing)))
    return found


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--cycle", type=int, default=None)
    ap.add_argument("--page", default=PAGE)
    ap.add_argument("--decisions", default=DECISIONS)
    args = ap.parse_args(argv)
    try:
        with open(args.page, encoding="utf-8") as fh:
            cycles = load_cycles(fh.read())
        with open(args.decisions, encoding="utf-8") as fh:
            decisions = json.load(fh)
    except (OSError, ValueError) as exc:
        print("cycle-decisions: %s" % exc, file=sys.stderr)
        return 2
    found = problems(cycles, decisions, args.cycle)
    for item in found:
        print("cycle-decisions: " + item, file=sys.stderr)
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main())
