#!/usr/bin/env python3
"""Weekly outcome metrics for the repo harness, written to one versioned data file.

The scorecard measures gate findings, not the product. This script counts what reached main, per ISO
week (UTC, by committer time), from git and gh and nothing else:

  fix share        fix / (feat + fix) commits on main's first-parent line. Main squash-merges, so
                   one commit is one pull request. Other types are counted but stay out of the share.
  escaped bugs     fix commits whose cause was merged in the 30 days before the fix. The cause is
                   found by blaming the lines the fix removed or changed, at the fix's parent: if any
                   of those lines was last written by a commit within 30 days before the fix, the fix
                   counts as escaped. A fix that only adds lines names no cause and counts as
                   unattributed, never as escaped. Docs, lock files and migrations are skipped: a
                   rewrapped paragraph or a regenerated snapshot is not a bug's cause.
  issue-to-deploy  hours from an issue opened to the first successful deploy whose commit contains
                   the pull request that closed it, attributed to the week of that deploy. Several
                   closing pull requests: the last deploy counts. A pull request that closes no issue
                   has no start time and is left out.
  sync streak      the app's unattended sync streaks (Done measure 1, issue #1623), from the JSON
                   `GET /api/v1/fleet/sync-streaks` answers (fleet:read, docs/OPERATIONS_RUNBOOK.md
                   section 13), passed as --sync-streaks. Filed under the ISO week of the reading's
                   asOf day as counts only: accounts, how many reached the target, the shortest current
                   streak. No account, provider or id is written: the file is public. Git cannot
                   recompute a past reading, so earlier weeks keep theirs from the file being replaced;
                   a later reading in the same week replaces that week's.

The file is docs/harness/outcome-metrics.json. It is the single source: the scorecard renders it and
computes nothing itself. It carries no generation time, so a rerun on the same history is a clean diff.
Bump SCHEMA_VERSION when a field changes meaning, and the scorecard's reader with it.

No model call, no secrets: the streak reading is fetched by whoever holds the fleet identity. Needs git
on PATH and an authenticated gh.

Usage:
  outcome_metrics.py [--since 2026-09-01] [--out docs/harness/outcome-metrics.json] [--base main]
                     [--sync-streaks sync-streaks.json]
"""
import argparse
import collections
import datetime
import json
import os
import re
import subprocess
import sys

SCHEMA_VERSION = 1
ESCAPE_WINDOW_DAYS = 30
REPO_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DEFAULT_OUT = os.path.join(REPO_ROOT, "docs", "harness", "outcome-metrics.json")
TYPE_RE = re.compile(r"^([a-z]+)(\([^)]*\))?!?:")
# A fix to these says nothing about which change introduced a bug.
NOT_A_CAUSE_RE = re.compile(
    r"\.(md|lock)$|package-lock\.json$|/Migrations/|\.Designer\.cs$|ModelSnapshot\.cs$")
SHA_RE = re.compile(r"^[0-9a-f]{40} ")


def git(repo, *args):
    return subprocess.run(["git", "-C", repo, *args], check=True, capture_output=True,
                          text=True, encoding="utf-8", errors="replace").stdout


def iso_week(epoch):
    year, week, _ = datetime.datetime.fromtimestamp(epoch, datetime.timezone.utc).isocalendar()
    return "%d-W%02d" % (year, week)


def parse_ts(text):
    return datetime.datetime.fromisoformat(text.replace("Z", "+00:00")).timestamp()


def week_start(week):
    year, number = week.split("-W")
    return datetime.date.fromisocalendar(int(year), int(number), 1).isoformat()


def commit_type(subject):
    m = TYPE_RE.match(subject)
    return m.group(1) if m else "other"


def main_commits(repo, base, since):
    """[(sha, committer epoch, subject)] on base's first-parent line, oldest first."""
    out = git(repo, "log", "--first-parent", "--reverse", "--since=" + since,
              "--format=%H%x09%ct%x09%s", base)
    commits = []
    for line in out.splitlines():
        sha, ts, subject = line.split("\t", 2)
        commits.append((sha, int(ts), subject))
    return commits


def removed_ranges(repo, sha):
    """{path: [(first line, count)]} of the lines `sha` removed or changed, in its parent's numbering."""
    out = git(repo, "diff", "-U0", "--no-renames", sha + "^", sha)
    ranges, path = collections.defaultdict(list), None
    for line in out.splitlines():
        if line.startswith("--- "):
            path = None if line == "--- /dev/null" else line[6:]
        elif line.startswith("@@") and path and not NOT_A_CAUSE_RE.search(path):
            m = re.match(r"@@ -(\d+)(?:,(\d+))? ", line)
            count = 1 if m.group(2) is None else int(m.group(2))
            if count:
                ranges[path].append((int(m.group(1)), count))
    return ranges


def cause_times(repo, sha):
    """Committer epochs of the commits that last wrote the lines `sha` removed or changed; None when
    it removed nothing, so it names no cause."""
    ranges = removed_ranges(repo, sha)
    if not ranges:
        return None
    times = {}
    for path, spans in ranges.items():
        cmd = ["blame", "--porcelain", "-w"]
        for first, count in spans:
            cmd += ["-L", "%d,%d" % (first, first + count - 1)]
        out = git(repo, *cmd, sha + "^", "--", path)
        current = None
        for line in out.splitlines():
            if SHA_RE.match(line):
                current = line[:40]
            elif line.startswith("committer-time "):
                times[current] = int(line.split()[1])
    return list(times.values())


def escaped_bugs(repo, fixes):
    """{sha: True escaped, False not, None unattributed} for each (sha, epoch) fix."""
    window = ESCAPE_WINDOW_DAYS * 86400
    verdict = {}
    for sha, ts in fixes:
        times = cause_times(repo, sha)
        verdict[sha] = None if times is None else any(ts - window <= t <= ts for t in times)
    return verdict


def percentile(values, q):
    ordered = sorted(values)
    pos = (len(ordered) - 1) * q
    lo = int(pos)
    hi = min(lo + 1, len(ordered) - 1)
    return ordered[lo] + (ordered[hi] - ordered[lo]) * (pos - lo)


def issue_to_deploy_hours(prs, issues, deploys, position):
    """[(week of deploy, hours)], one per closed issue.

    prs: [{"merge": sha, "issues": [numbers]}]; issues: {number: opened epoch};
    deploys: [(epoch, sha)] of successful deploys; position: {sha: place on main's first-parent line}.
    A deploy of commit D holds every commit at or before D on that line; a deploy of a commit off the
    line (a branch build, a commit before the window) holds none that are counted."""
    deploys = sorted((ts, sha) for ts, sha in deploys if sha in position)
    deployed = {}
    for pr in prs:
        if pr["merge"] not in position:
            continue
        done = next((ts for ts, sha in deploys if position[pr["merge"]] <= position[sha]), None)
        if done is None:
            continue
        for number in pr["issues"]:
            if number in issues:
                deployed[number] = max(deployed.get(number, 0), done)
    return [(iso_week(done), (done - issues[number]) / 3600) for number, done in deployed.items()
            if done >= issues[number]]


def sync_streak_reading(report):
    """(ISO week, counts) of one sync-streaks answer."""
    as_of = datetime.date.fromisoformat(report["asOf"])
    accounts = report["accounts"]
    year, week, _ = as_of.isocalendar()
    return "%d-W%02d" % (year, week), {
        "as_of": as_of.isoformat(),
        "target_days": report["targetDays"],
        "accounts": len(accounts),
        "meeting_target": sum(1 for a in accounts if a["meetsTarget"]),
        "shortest_days": min((a["currentDays"] for a in accounts), default=None),
        "all_meet_target": report["allMeetTarget"],
    }


def kept_sync_streaks(previous):
    """{week: sync_streak} from an earlier data file of this schema; {} when there is none."""
    if not previous or previous.get("schema_version") != SCHEMA_VERSION:
        return {}
    return {w["week"]: w["sync_streak"] for w in previous.get("weeks", []) if w.get("sync_streak")}


def build(repo, base, since, fetch, sync_streaks=None, previous=None):
    """The data file as a dict. `fetch` is the gh side: fetch(since) -> (prs, issues, deploys).
    `sync_streaks` is one sync-streaks answer or None; `previous` the data file being replaced, or None."""
    commits = main_commits(repo, base, since)
    fixes = [(sha, ts) for sha, ts, subject in commits if commit_type(subject) == "fix"]
    escaped = escaped_bugs(repo, fixes)
    prs, issues, deploys = fetch(since)

    position = {sha: i for i, (sha, _, _) in enumerate(commits)}
    weeks = collections.defaultdict(lambda: {"feat": 0, "fix": 0, "other": 0, "escaped_bugs": 0,
                                             "unattributed_fixes": 0, "hours": []})
    for sha, ts, subject in commits:
        w = weeks[iso_week(ts)]
        kind = commit_type(subject)
        w[kind if kind in ("feat", "fix") else "other"] += 1
        if kind == "fix":
            if escaped[sha] is None:
                w["unattributed_fixes"] += 1
            elif escaped[sha]:
                w["escaped_bugs"] += 1
    for week, hours in issue_to_deploy_hours(prs, issues, deploys, position):
        weeks[week]["hours"].append(hours)
    readings = kept_sync_streaks(previous)
    if sync_streaks is not None:
        week, counts = sync_streak_reading(sync_streaks)
        readings[week] = counts
    first_week = iso_week(parse_ts(since + "T00:00:00Z"))
    for week in readings:
        if week >= first_week:
            weeks[week]  # a reading taken in a week with no commit on main still gets its row

    rows = []
    for week in sorted(weeks):
        w = weeks[week]
        hours = w.pop("hours")
        total = w["feat"] + w["fix"]
        rows.append({
            "week": week, "start": week_start(week), **w,
            "fix_share": round(w["fix"] / total, 3) if total else None,
            "issue_to_deploy": {
                "issues": len(hours),
                "median_hours": round(percentile(hours, 0.5), 1) if hours else None,
                "p90_hours": round(percentile(hours, 0.9), 1) if hours else None,
            },
            "sync_streak": readings.get(week),
        })
    return {
        "schema_version": SCHEMA_VERSION,
        "source": {"base": base, "head": git(repo, "rev-parse", base).strip(), "since": since,
                   "escape_window_days": ESCAPE_WINDOW_DAYS},
        "weeks": rows,
    }


def gh_json(repo, *args):
    out = subprocess.run(["gh", *args], check=True, capture_output=True, text=True, cwd=repo).stdout
    return json.loads(out)


def gh_fetch(repo):
    def fetch(since):
        prs = [{"merge": p["mergeCommit"]["oid"], "issues": [i["number"] for i in p["closingIssuesReferences"]]}
               for p in gh_json(repo, "pr", "list", "--state", "merged", "--base", "main", "--limit", "5000",
                                "--search", "merged:>=" + since,
                                "--json", "mergeCommit,closingIssuesReferences")
               if p.get("mergeCommit") and p["closingIssuesReferences"]]
        wanted = {n for p in prs for n in p["issues"]}
        issues = {i["number"]: parse_ts(i["createdAt"])
                  for i in gh_json(repo, "issue", "list", "--state", "all", "--limit", "5000",
                                   "--json", "number,createdAt") if i["number"] in wanted}
        deploys = [(parse_ts(r["updatedAt"]), r["headSha"])
                   for r in gh_json(repo, "run", "list", "--workflow", "deploy.yml", "--status", "success",
                                    "--limit", "5000", "--json", "headSha,updatedAt")]
        return prs, issues, deploys
    return fetch


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--since", default="2026-09-01", help="first day counted (default: the Sep-Dec 2026 baseline)")
    ap.add_argument("--base", default="main")
    ap.add_argument("--repo", default=REPO_ROOT)
    ap.add_argument("--out", default=DEFAULT_OUT)
    ap.add_argument("--sync-streaks", help="a saved answer of GET /api/v1/fleet/sync-streaks, filed under its week")
    args = ap.parse_args(argv)
    sync_streaks = previous = None
    if args.sync_streaks:
        with open(args.sync_streaks, encoding="utf-8") as fh:
            sync_streaks = json.load(fh)
    if os.path.exists(args.out):
        with open(args.out, encoding="utf-8") as fh:
            previous = json.load(fh)
    data = build(args.repo, args.base, args.since, gh_fetch(args.repo), sync_streaks, previous)
    with open(args.out, "w", encoding="utf-8") as fh:
        json.dump(data, fh, indent=2)
        fh.write("\n")
    print("wrote %d weeks to %s" % (len(data["weeks"]), args.out))
    return 0


if __name__ == "__main__":
    sys.exit(main())
