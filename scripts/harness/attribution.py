#!/usr/bin/env python3
"""Outer-loop attribution for the repo harness: one JSON summary over a window of no-mistakes runs.

Reads, never writes (the only write is the optional --out / --embed-into target):
  <state-dir>/state.sqlite          opened read-only (SQLite URI mode=ro)
  <state-dir>/logs/<run>/review.log, push.log, rebase.log     (test.log is never opened)
  .claude/hooks.log.jsonl           this repo's log by default, more via --hooks-log (repeatable)

The hook log is gitignored and written per working tree (see .devclaw/memory/hook-log-is-per-worktree.md),
so an absent log is the normal case. "No fires" and "never measured" are different facts and every retire
condition on the scorecard is phrased as no fires for two consecutive cycles, so hooks.measured says
whether any log was read at all and hooks.sources names each path with its line count. Only records
stamped between the first run's creation and the last run's end are counted: the logs keep growing, so
an unbounded read would re-count one cycle's fires in the next.

No model call, no network, no secrets: only counts, run ids, branch names and finding ids leave
the summary; finding text is used for classification and is not emitted into it, nor into the page.
The one exception is --retro-out, a local file for the judgement half of the loop: the findings of
the window grouped by defect class, which the `retro` skill reads to propose one mechanism per class
(docs/harness/retro-cycle.md). It is never embedded and never committed.

Owner classes are the 2026-11-16 taxonomy (disposition, gate_error, decomposition, harness_load).
The assignment is mechanical, by the rules in classify_owner(); it is a first cut for a human to
read, not a verdict. Metric of record is recurrence per defect class and rounds per run, never the
raw findings count.

A retire condition is phrased over two consecutive cycles, so one reading cannot decide one.
--archive-cycle appends the condensed reading of this run to the scorecard's cycle history, which is
the only record a later cycle can compare against; the live summary block is overwritten every run, so
an --embed-into run without --archive-cycle warns that it recorded nothing.
A window with fewer runs than --window is refused by --archive-cycle: a short cycle must not read as quiet.

Usage:
  attribution.py --window 20 [--since-ts EPOCH] [--repo-match finance-sentry]
                 [--state-dir ~/.no-mistakes] [--hooks-log PATH ...  default: <repo>/.claude/hooks.log.jsonl]
                 [--out summary.json] [--embed-into docs/harness/scorecard.html]
                 [--archive-cycle [--cycle-note TEXT]] [--retro-out retro-packet.md]
"""
import argparse
import calendar
import datetime
import json
import os
import re
import sqlite3
import sys
import time
from collections import Counter, defaultdict

SCHEMA_VERSION = 1
REPO_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DEFAULT_HOOKS_LOG = os.path.join(REPO_ROOT, ".claude", "hooks.log.jsonl")
OWNERS = ("disposition", "gate_error", "decomposition", "harness_load")
CLASSES = ("correctness", "scope", "docs", "style", "missing-test", "perf", "rule-violation")
LINKED_ONLY_DOCS = ("money-semantics", "finance-framework", "app-state.md", "qa.md", "ai-pipeline")
EMBED_RE = re.compile(
    r'(<script type="application/json" id="summary">).*?(</script>)', re.S)
# The cycle history is JS source, not a JSON block: the scorecard is one self-contained file and the
# test render harness only wires textContent for the summary block, so history has to be executable.
# It stays pure JSON between the sentinels so this script can extend it without a JS parser.
CYCLES_RE = re.compile(
    r"(/\* cycles:begin.*?\*/\s*const CYCLES = )(\[.*?\])(;\s*/\* cycles:end \*/)", re.S)
MAX_CYCLES = 8  # a retire condition reads two; keep a few more for trend, drop the rest

CLASS_RULES = (  # first match wins; order matters
    ("rule-violation", re.compile(r"file organi[sz]ation|AGENTS\.md|constitution|\brule\b.*\bviolat", re.I)),
    ("missing-test", re.compile(r"\b(e2e|unit test|test coverage|no test|assert|flaky|spec file)\b", re.I)),
    ("docs", re.compile(r"\b(docs?|documentation|readme|stale|comment|jsdoc|\.md)\b", re.I)),
    ("perf", re.compile(r"\b(perf|performance|latency|uncached|n\+1|slow)\b", re.I)),
    ("scope", re.compile(r"\b(unrequested|beyond the (ask|brief|intent)|out of scope|scope|not (asked|requested)|intent)\b", re.I)),
    ("style", re.compile(r"\b(style|naming|cosmetic|dead code|unused|trivial|identical shape)\b", re.I)),
)


def classify_class(finding):
    cat = (finding.get("category") or "").strip().lower()
    if cat in CLASSES:
        return cat
    text = finding.get("description") or ""
    for name, rx in CLASS_RULES:
        if rx.search(text):
            return name
    return "correctness"


def classify_owner(finding, selected):
    """Mechanical owner class. `selected` = the finding was sent to a fix round."""
    action = finding.get("action")
    text = (finding.get("description") or "").lower()
    if action == "no-op":
        return "gate_error"            # reviewer note that changes nothing
    if not selected:
        return "gate_error"            # declined, argued down, or shipped unfixed
    if any(d in text for d in LINKED_ONLY_DOCS):
        return "harness_load"          # rule lives in a doc that is linked, not auto-loaded
    if action == "ask-user" and (classify_class(finding) == "scope" or "intent" in text or "brief" in text):
        return "decomposition"         # the brief or spec left the choice open
    return "disposition"               # worker or fixer own the defect


def open_ro(state_dir):
    path = os.path.join(state_dir, "state.sqlite")
    return sqlite3.connect("file:%s?mode=ro" % path, uri=True)


def read_lines(path, warnings, label):
    try:
        with open(path, "r", encoding="utf-8", errors="replace") as fh:
            return fh.read().splitlines()
    except FileNotFoundError:
        return []
    except OSError as exc:
        warnings.append({"source": label, "problem": "unreadable: %s" % exc.__class__.__name__})
        return []


def read_hook_source(path, warnings):
    """(present, lines) for one hook log. A log that cannot be read is reported missing, never counted
    as zero fires: that difference is what keeps a quiet cycle from retiring a working mechanism."""
    try:
        with open(path, "r", encoding="utf-8", errors="replace") as fh:
            return True, fh.read().splitlines()
    except FileNotFoundError:
        warnings.append({"source": "hooks-log", "problem": "missing", "path": path})
        return False, []
    except OSError as exc:
        warnings.append({"source": "hooks-log", "problem": "unreadable: %s" % exc.__class__.__name__,
                         "path": path})
        return False, []


def pick_runs(conn, repo_match, window, since_ts):
    sql = ("SELECT r.id, r.branch, r.status, r.created_at, r.updated_at FROM runs r JOIN repos p ON p.id = r.repo_id "
           "WHERE (p.upstream_url LIKE ? OR p.working_path LIKE ?)")
    args = ["%" + repo_match + "%"] * 2
    if since_ts is not None:
        sql += " AND r.created_at >= ?"
        args.append(since_ts)
    # Oldest first within the window; --window takes the N earliest runs after --since-ts, or the N latest overall.
    if since_ts is not None:
        sql += " ORDER BY r.created_at ASC LIMIT ?"
    else:
        sql = "SELECT * FROM (" + sql + " ORDER BY r.created_at DESC LIMIT ?) ORDER BY 4 ASC"
    args.append(window)
    return conn.execute(sql, args).fetchall()


def run_findings(conn, run_id, warnings):
    """Distinct findings per run: first round in which an id+file appears, with whether it was selected."""
    rows = conn.execute(
        "SELECT sr.step_name, r.round, r.findings_json, r.selected_finding_ids FROM step_rounds r "
        "JOIN step_results sr ON sr.id = r.step_result_id WHERE sr.run_id = ? "
        "AND sr.step_name IN ('review','test','document') ORDER BY sr.step_name, r.round", (run_id,)).fetchall()
    seen, out, rounds = set(), [], Counter()
    for step, rnd, fj, sel in rows:
        if step == "review":
            rounds["review"] += 1
        if not fj:
            continue
        try:
            findings = json.loads(fj).get("findings") or []
            selected = set(json.loads(sel)) if sel else set()
        except (ValueError, AttributeError, TypeError):
            warnings.append({"source": "state.sqlite", "run": run_id, "problem": "unparseable findings_json"})
            continue
        for f in findings:
            key = (step, f.get("id"), f.get("file"))
            if key in seen:
                continue
            seen.add(key)
            f = dict(f, _step=step)
            f["_selected"] = f.get("id") in selected
            out.append(f)
    return out, rounds["review"]


def hook_ts(rec):
    return calendar.timegm(time.strptime(rec["ts"], "%Y-%m-%dT%H:%M:%SZ"))


def summarize_hooks(paths, warnings, window):
    """Counts only records stamped inside window = (first run created_at, last run end), epoch seconds:
    the logs outlive the window and a later cycle re-reads them, so an unbounded read would archive the
    same fires under every cycle. A record whose ts cannot be placed in the window is a corrupt line."""
    lo, hi = window
    fires, blocks, bad = Counter(), Counter(), 0
    decisions = defaultdict(Counter)
    sources = []
    if not paths:
        warnings.append({"source": "hooks-log", "problem": "not requested",
                         "detail": "no hook log was read, so fires are unmeasured rather than zero"})
    for p in paths:
        present, lines = read_hook_source(p, warnings)
        sources.append({"path": p, "present": present, "lines": len(lines)})
        for n, line in enumerate(lines, 1):
            if not line.strip():
                continue
            try:
                rec = json.loads(line)
                hook, decision = rec["hook"], str(rec["decision"])
                stamp = hook_ts(rec)
            except (ValueError, KeyError, TypeError):
                bad += 1
                warnings.append({"source": "hooks-log", "file": os.path.basename(p), "line": n,
                                 "problem": "corrupt line skipped"})
                continue
            if not lo <= stamp <= hi:
                continue
            fires[hook] += 1
            decisions[hook][decision.split(":")[0]] += 1
            if decision.startswith("block"):
                blocks[hook] += 1
    hooks = {h: {"fires": fires[h], "blocks": blocks[h], "decisions": dict(decisions[h])} for h in sorted(fires)}
    return {"per_hook": hooks, "total_fires": sum(fires.values()), "total_blocks": sum(blocks.values()),
            "corrupt_lines": bad, "measured": any(src["present"] for src in sources), "sources": sources}


def build(args, detail=None):
    """The summary. `detail`, when a list, also receives one record per finding (with its text) for the
    retro packet; the summary itself never carries finding text."""
    warnings = []
    conn = open_ro(args.state_dir)
    try:
        runs = pick_runs(conn, args.repo_match, args.window, args.since_ts)
        per_run, owners, classes = [], Counter(), Counter()
        class_runs = defaultdict(set)
        owner_class = defaultdict(Counter)
        conflicts = pushes = 0
        for run_id, branch, status, created, updated in runs:
            findings, review_rounds = run_findings(conn, run_id, warnings)
            logdir = os.path.join(args.state_dir, "logs", run_id)
            rebase = read_lines(os.path.join(logdir, "rebase.log"), warnings, "rebase.log")
            push = read_lines(os.path.join(logdir, "push.log"), warnings, "push.log")
            review = read_lines(os.path.join(logdir, "review.log"), warnings, "review.log")
            run_conflicts = sum(1 for ln in rebase if "conflicts detected" in ln)
            run_pushes = sum(1 for ln in push if "pushed successfully" in ln)
            fix_rounds = sum(1 for ln in review if ln.startswith("user-fix round starting"))
            conflicts += run_conflicts
            pushes += run_pushes
            for f in findings:
                o, c = classify_owner(f, f["_selected"]), classify_class(f)
                if detail is not None:
                    detail.append({"run": run_id, "branch": branch, "step": f["_step"], "id": f.get("id"),
                                   "file": f.get("file"), "severity": f.get("severity"), "action": f.get("action"),
                                   "selected": f["_selected"], "owner": o, "class": c,
                                   "description": f.get("description") or ""})
                owners[o] += 1
                classes[c] += 1
                owner_class[o][c] += 1
                class_runs[c].add(run_id)
            per_run.append({"run": run_id, "branch": branch, "status": status, "created_at": created,
                            "ended_at": updated, "review_rounds": review_rounds, "fix_rounds": fix_rounds,
                            "findings": len(findings), "rebase_conflicts": run_conflicts, "pushes": run_pushes})
    finally:
        conn.close()
    n = len(per_run)
    rounds = [r["review_rounds"] for r in per_run]
    summary = {
        "schema": SCHEMA_VERSION,
        "window": {"runs": n, "requested": args.window, "since_ts": args.since_ts,
                   "first_run": per_run[0]["run"] if per_run else None,
                   "last_run": per_run[-1]["run"] if per_run else None},
        "findings_by_owner": {o: owners[o] for o in OWNERS},
        "findings_total": sum(owners.values()),
        "owner_by_class": {o: dict(owner_class[o]) for o in OWNERS},
        "recurrence_by_class": {c: {"findings": classes[c], "runs": len(class_runs[c]),
                                    "recurring": len(class_runs[c]) >= 2} for c in CLASSES},
        "review_rounds": {"per_run": {r["run"]: r["review_rounds"] for r in per_run},
                          "mean": round(sum(rounds) / n, 2) if n else 0, "max": max(rounds) if rounds else 0},
        "rebase_conflicts": conflicts,
        "pushes": pushes,
        "hooks": summarize_hooks(
            args.hooks_log, warnings,
            (min(r["created_at"] for r in per_run), max(r["ended_at"] for r in per_run)) if per_run else (0, -1)),
        "runs": per_run,
        "warnings": warnings,
    }
    return summary

RETRO_TEXT_MAX = 400  # one finding's description in the packet; a review paragraph is not a defect class


def one_line(text, limit=RETRO_TEXT_MAX):
    text = " ".join((text or "").split())
    return text if len(text) <= limit else text[:limit - 1] + "\u2026"


def retro_packet(summary, detail):
    """Markdown the `retro` skill reads: this window's findings grouped by defect class, most-recurring
    first, with the owner split and the hook counts. Deterministic and local; the judgement stays with retro.

    The page's recurrence rule reads here too: a class seen in two or more runs is a mechanism candidate,
    a class seen in one run is only watched. This file carries finding text, so it is written where the
    caller asks and is never embedded in the scorecard.
    """
    w, hooks = summary["window"], summary["hooks"]
    out = ["# Retro packet: %d no-mistakes runs, %s to %s" % (w["runs"], w["first_run"], w["last_run"]), "",
           "Findings: %d. By owner: %s. Review rounds per run: mean %s, max %s. Rebase conflicts: %d." % (
               summary["findings_total"],
               ", ".join("%s %d" % (o, summary["findings_by_owner"][o]) for o in OWNERS),
               summary["review_rounds"]["mean"], summary["review_rounds"]["max"], summary["rebase_conflicts"]),
           ("Hooks: %s." % ", ".join("%s %d fires, %d blocks" % (h, v["fires"], v["blocks"])
                                     for h, v in hooks["per_hook"].items())
            if hooks["measured"] and hooks["per_hook"] else
            "Hooks: not measured, so no hook count below is a zero."), "",
           "Run the `retro` skill over this and write the output as docs/harness/retro-cycle.md says: one "
           "mechanism per class seen in two or more runs, a mechanical class gets a deterministic check, a "
           "judgement class a standard or an AGENTS.md pointer, anything fleet-wide goes to the owner.", ""]
    by_class = defaultdict(list)
    for rec in detail:
        by_class[rec["class"]].append(rec)
    order = sorted(by_class, key=lambda c: (-len({r["run"] for r in by_class[c]}), -len(by_class[c]), c))
    for cls in order:
        recs = by_class[cls]
        runs = {r["run"] for r in recs}
        owner_split = Counter(r["owner"] for r in recs)
        out.append("## %s: %d findings in %d of %d runs (%s)" % (
            cls, len(recs), len(runs), w["runs"], "recurring" if len(runs) >= 2 else "seen once, watch"))
        out.append("Owner: " + ", ".join("%s %d" % (o, owner_split[o]) for o in OWNERS if owner_split[o]))
        out.append("")
        for r in recs:
            out.append("- run %s, %s: %s, %s, %s, %s, %s: %s" % (
                r["run"], r["id"], r["owner"], r["step"], r["action"],
                "selected" if r["selected"] else "not selected", r["file"] or "-", one_line(r["description"])))
        out.append("")
    quiet = [c for c in CLASSES if c not in by_class]
    out.append("No findings in: %s." % (", ".join(quiet) if quiet else "no class"))
    return "\n".join(out) + "\n"


def condense(summary, cycle, note):
    """The reading a later cycle needs to decide a retire condition, and nothing else.

    Only the fields a retire condition is phrased against survive: a full summary per cycle would grow
    the page without end, and per-run detail is already in the run logs. `hooks.measured` rides along
    because an unread hook log, or one read from only some of its trees, must never be read back as a quiet cycle.
    """
    last = summary["runs"][-1] if summary["runs"] else None
    hooks = summary["hooks"]
    return {
        "cycle": cycle,
        "date": (datetime.datetime.fromtimestamp(last["created_at"], datetime.timezone.utc).date().isoformat()
                 if last and last.get("created_at") else None),
        "window": {"runs": summary["window"]["runs"], "requested": summary["window"]["requested"]},
        "note": note,
        "findings_total": summary["findings_total"],
        "findings_by_owner": dict(summary["findings_by_owner"]),
        "recurrence_by_class": {c: v["findings"] for c, v in summary["recurrence_by_class"].items()},
        "review_rounds": {"mean": summary["review_rounds"]["mean"], "max": summary["review_rounds"]["max"]},
        "rebase_conflicts": summary["rebase_conflicts"],
        "hooks": {"measured": hooks["measured"], "corrupt_lines": hooks["corrupt_lines"],
                  "sources": len([src for src in hooks["sources"] if src["present"]]),
                  "sources_absent": len([src for src in hooks["sources"] if not src["present"]]),
                  "per_hook": {h: {"fires": v["fires"], "blocks": v["blocks"], "decisions": dict(v["decisions"])}
                               for h, v in hooks["per_hook"].items()}},
    }


def archive_cycle(page, summary, note):
    """Append this reading to the page's cycle history. Returns the new page text, or None if the
    sentinels are missing — the same loud failure as an embed target without a summary block."""
    m = CYCLES_RE.search(page)
    if not m:
        return None
    try:
        history = json.loads(m.group(2))
    except ValueError:
        return None
    cycle = max([c.get("cycle") or 0 for c in history], default=0) + 1
    history = (history + [condense(summary, cycle, note)])[-MAX_CYCLES:]
    text = json.dumps(history, indent=2, sort_keys=True).replace("</", "<\\/")
    return page[:m.start(2)] + text + page[m.end(2):]


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--window", type=int, default=20, help="number of runs (default 20)")
    ap.add_argument("--since-ts", type=int, default=None, help="epoch; take the first N runs created at or after it")
    ap.add_argument("--repo-match", default="finance-sentry")
    ap.add_argument("--state-dir", default=os.path.expanduser("~/.no-mistakes"))
    # Repeatable; one path is one working tree, not one project. Defaulting to this repo's log keeps a
    # cycle from silently omitting the input acceptance 1 names.
    ap.add_argument("--hooks-log", action="append", default=None, metavar="PATH",
                    help="hook log to read (default: %s)" % DEFAULT_HOOKS_LOG)
    ap.add_argument("--out")
    ap.add_argument("--embed-into", help="scorecard HTML whose summary block is replaced")
    ap.add_argument("--archive-cycle", action="store_true",
                    help="also append this reading to the --embed-into page's cycle history")
    ap.add_argument("--cycle-note", default=None, help="provenance for the archived cycle record")
    ap.add_argument("--retro-out", metavar="PATH",
                    help="write this window's findings, grouped by defect class, for the retro skill "
                         "(carries finding text: keep it out of the repo)")
    args = ap.parse_args(argv)
    # Rejected before reading anything: the same print-and-return-2 shape as a malformed embed target.
    if args.archive_cycle and not args.embed_into:
        print("--archive-cycle needs --embed-into: the cycle history lives in the scorecard", file=sys.stderr)
        return 2
    if args.retro_out and os.path.realpath(args.retro_out).startswith(os.path.realpath(REPO_ROOT) + os.sep):
        print("--retro-out carries finding text and must not be written inside the repo: %s" % args.retro_out,
              file=sys.stderr)
        return 2
    if args.hooks_log is None:
        args.hooks_log = [DEFAULT_HOOKS_LOG]
    detail = [] if args.retro_out else None
    summary = build(args, detail)
    window = summary["window"]
    if args.archive_cycle and window["runs"] < window["requested"]:
        print("refusing to archive an incomplete window: %d of %d runs exist, and a short cycle read back "
              "as quiet would retire a mechanism on silence" % (window["runs"], window["requested"]),
              file=sys.stderr)
        return 2
    text = json.dumps(summary, indent=2, sort_keys=True)
    if args.out:
        with open(args.out, "w", encoding="utf-8") as fh:
            fh.write(text + "\n")
    if args.retro_out:
        with open(args.retro_out, "w", encoding="utf-8") as fh:
            fh.write(retro_packet(summary, detail))
    if args.embed_into:
        with open(args.embed_into, "r", encoding="utf-8") as fh:
            page = fh.read()
        if not EMBED_RE.search(page):
            print("no summary block in %s" % args.embed_into, file=sys.stderr)
            return 2
        safe = text.replace("</", "<\\/")
        page = EMBED_RE.sub(lambda m: m.group(1) + "\n" + safe + "\n" + m.group(2), page, count=1)
        if args.archive_cycle:
            archived = archive_cycle(page, summary, args.cycle_note)
            if archived is None:
                print("no readable cycle history block in %s" % args.embed_into, file=sys.stderr)
                return 2
            page = archived
        with open(args.embed_into, "w", encoding="utf-8") as fh:
            fh.write(page)
        if not args.archive_cycle:
            # Cycle 1 of this scorecard was embedded without --archive-cycle and had to be
            # hand-transcribed from an issue comment that truncated its review rounds and
            # recurrence away. Losing a reading is silent otherwise: the page looks refreshed.
            print("warning: %s now holds this reading, but it is not a cycle. The next --embed-into "
                  "run overwrites it and no retire condition can read it; re-run with --archive-cycle "
                  "to record it." % args.embed_into, file=sys.stderr)
    if not args.out:
        print(text)
    return 0


if __name__ == "__main__":
    sys.exit(main())
