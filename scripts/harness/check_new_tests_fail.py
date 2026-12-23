#!/usr/bin/env python3
"""Checks that a pull request's new backend tests fail when its production code is put back to the merge base (#1615).

A new test that still passes without the change it covers does not guard that change. The check takes each test
attribute the diff adds under backend/tests, checks out the head in a scratch worktree, returns every non-test path
to its state at the merge base and runs those tests. A test that passes there is named and the check exits 1.
A test that fails there is the intended result. A test that does not compile without the change is named as
build-broken: it cannot show anything about behaviour, so it does not fail the check. A test that never ran fails
the check, and so does a test run that stopped for a reason other than a compile error (a restore failure, say).
A test project the change deletes is put back too, so the base solution file still loads. A change with no production path has nothing to put back, so the check says so and passes. So does a change whose
other paths CI's area classifier keeps out of the backend area, such as docs and frontend files.

Usage: check_new_tests_fail.py --base REF [--head REF] [--solution PATH]
Runs `dotnet test` in a scratch worktree. Exits 1 and names each problem.
"""
import argparse
import os
import re
import shutil
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

REPO = os.path.realpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
TEST_ROOT = "backend/tests/"
SOLUTION = "backend/FinanceSentry.sln"
AREAS = os.path.join(REPO, ".github", "scripts", "changed-areas.sh")
TEST_ATTR = re.compile(r"^\s*\[(Fact|Theory|Test|TestMethod)\b")
METHOD = re.compile(r"\b(\w+)\s*\(")
COMPILE_ERROR = re.compile(r"error CS\d+")
TRX_NS = "{http://microsoft.com/schemas/VisualStudio/TeamTest/2010}"
FAILED_OUTCOMES = {"Failed", "Error", "Timeout", "Aborted"}


def git(repo, *args):
    return subprocess.run(["git", "-C", repo, *args], check=True, capture_output=True, text=True).stdout


def parse_added_tests(diff_text):
    """(path, method) for each test attribute a unified diff adds under TEST_ROOT.

    The method is the first call-like name on the added line after the attribute; attributes stacked above it
    ([Trait], [InlineData]) are skipped. An attribute and method on one line is taken as is.
    """
    found = []
    path = None
    pending = False
    for line in diff_text.splitlines():
        if line.startswith("+++ "):
            path = line[6:] if line.startswith("+++ b/") else None
            pending = False
        elif line.startswith("@@") or line.startswith("diff --git"):
            pending = False
        elif line.startswith("+"):
            body = line[1:]
            if TEST_ATTR.match(body):
                parts = body.split("]", 1)
                method = METHOD.search(parts[1]) if len(parts) == 2 else None
                if method:
                    found.append((path, method.group(1)))
                    pending = False
                else:
                    pending = True
            elif pending and not body.lstrip().startswith("["):
                method = METHOD.search(body)
                if method:
                    found.append((path, method.group(1)))
                pending = False
    return [(p, n) for p, n in found if p and p.startswith(TEST_ROOT) and p.endswith(".cs")]


def short_name(test_name):
    """The method name of a TRX test name such as 'Ns.Class.Method(arg: 1)'."""
    return test_name.split("(", 1)[0].rsplit(".", 1)[-1]


def outcomes(trx_text):
    found = {}
    for result in ET.fromstring(trx_text).iter(TRX_NS + "UnitTestResult"):
        found.setdefault(short_name(result.get("testName", "")), []).append(result.get("outcome", ""))
    return found


def read_outcomes(results_dir):
    """The outcomes of every TRX file in results_dir, one per test project, or None when the run wrote none."""
    found = None
    names = sorted(os.listdir(results_dir)) if os.path.isdir(results_dir) else []
    for name in names:
        if not name.endswith(".trx"):
            continue
        with open(os.path.join(results_dir, name), encoding="utf-8") as fh:
            found = {} if found is None else found
            for test, outs in outcomes(fh.read()).items():
                found.setdefault(test, []).extend(outs)
    return found


def verdict(outs):
    """'fails' when any row fails (the test guards the change), 'passes' when every row passes, else 'not-run'."""
    if any(o in FAILED_OUTCOMES for o in outs):
        return "fails"
    if outs and all(o == "Passed" for o in outs):
        return "passes"
    return "not-run"


def built(output, path):
    """Whether dotnet reported an assembly for the test project that holds path (backend/tests/<name>/...)."""
    project = path[len(TEST_ROOT):].split("/", 1)[0]
    return re.search(r"-> .*[/\\]%s\.dll\s*$" % re.escape(project), output, re.MULTILINE) is not None


def touches_backend(paths):
    """Whether CI's area classifier (.github/scripts/changed-areas.sh) puts any of paths in the backend area.

    The classifier is the one rule for what the backend job builds and tests; a path it does not know counts as
    backend, as it does in CI. It is read from this checkout, not from the repository under check.
    """
    fd, areas = tempfile.mkstemp(prefix="areas-")
    os.close(fd)
    try:
        # In CI, GITHUB_OUTPUT is this step's own output file; the classifier must not write its areas there.
        env = dict(os.environ, GITHUB_OUTPUT=areas)
        subprocess.run(["bash", AREAS, "backend-ci.yml", "-"], input="\n".join(paths) + "\n", env=env,
                       check=True, capture_output=True, text=True)
        with open(areas, encoding="utf-8") as fh:
            return "backend=true" in fh.read().splitlines()
    finally:
        os.remove(areas)


def merge_base(repo, base, head):
    return git(repo, "merge-base", base, head).strip()


def revert_production(tree, mb, paths):
    """Put each path back to its state at the merge base: restore it if the base has it, delete it if not."""
    in_base = set(git(tree, "ls-tree", "-r", "--name-only", mb).splitlines())
    for path in paths:
        full = os.path.join(tree, path)
        if path not in in_base and os.path.lexists(full):
            os.remove(full)
    back = [p for p in paths if p in in_base]
    if back:
        git(tree, "checkout", mb, "--", *back)


def dotnet_test(tree, solution, names, results_dir):
    flt = "|".join("FullyQualifiedName~" + n for n in names)
    proc = subprocess.run(
        ["dotnet", "test", solution, "-c", "Release", "--filter", flt,
         # A prefix, not a file name: every test project of the solution writes its own TRX, and one name would
         # leave only the last project's results.
         "--logger", "trx;LogFilePrefix=results", "--results-directory", results_dir, "--verbosity", "minimal"],
        cwd=tree, capture_output=True, text=True)
    return proc.returncode, proc.stdout + proc.stderr


def check(repo, base, head, solution, runner):
    """Returns (exit code, {test: verdict}, lines to print)."""
    mb = merge_base(repo, base, head)
    head_sha = git(repo, "rev-parse", head).strip()
    tests = sorted(set(parse_added_tests(git(repo, "diff", "--unified=0", "--no-renames", mb, head_sha, "--", TEST_ROOT))))
    if not tests:
        return 0, {}, ["no new backend tests in this change"]
    paths = git(repo, "diff", "--name-only", "--no-renames", mb, head_sha).splitlines()
    production = [p for p in paths if not p.startswith(TEST_ROOT)]
    if not production:
        return 0, {}, ["no production change to put back, so the new tests are not run against base"]
    if not touches_backend(production):
        return 0, {}, ["no backend change to put back: CI's area classifier puts none of the %d other changed paths "
                       "in the backend area, so the new tests are not run against base" % len(production)]
    names = sorted({n for _, n in tests})
    where = {}
    for path, name in tests:
        where.setdefault(name, path)

    scratch = tempfile.mkdtemp(prefix="new-tests-")
    tree = os.path.join(scratch, "tree")
    results_dir = os.path.join(scratch, "results")
    try:
        git(repo, "worktree", "add", "--detach", tree, head_sha)
        revert_production(tree, mb, production)
        # The reverted solution file lists the test projects the change deleted, so restoring those projects keeps it
        # loadable. A file deleted from a project that survives stays deleted: put back, it could fail to compile there.
        deleted = git(repo, "diff", "--name-only", "--diff-filter=D", "--no-renames", mb, head_sha, "--", TEST_ROOT).splitlines()
        project_dirs = [os.path.dirname(f) + "/" for f in deleted if f.endswith(".csproj")]
        revert_production(tree, mb, [f for f in deleted if any(f.startswith(d) for d in project_dirs)])
        rc, output = runner(tree, solution, names, results_dir)
        results = read_outcomes(results_dir)
    finally:
        subprocess.run(["git", "-C", repo, "worktree", "remove", "--force", tree], capture_output=True)
        shutil.rmtree(scratch, ignore_errors=True)

    if results is None and rc != 0 and not COMPILE_ERROR.search(output):
        tail = " | ".join(output.strip().splitlines()[-5:])
        return 1, {}, ["the test run did not finish, so nothing is shown: " + tail]
    if results is None:
        verdicts = {n: "build-broken" if rc != 0 else "not-run" for n in names}
    else:
        verdicts = {n: verdict(results.get(n, [])) for n in names}
        # One project failing to compile leaves the others to run, so results exist and its tests are only absent.
        if COMPILE_ERROR.search(output):
            for name in names:
                if name not in results and not built(output, where[name]):
                    verdicts[name] = "build-broken"

    lines = []
    for name in names:
        kind = verdicts[name]
        if kind == "passes":
            lines.append("passes without its change: %s (%s)" % (name, where[name]))
        elif kind == "not-run":
            lines.append("did not run: %s (%s)" % (name, where[name]))
        elif kind == "build-broken":
            lines.append("does not compile without its change, so it shows nothing about behaviour: %s (%s)" % (name, where[name]))
        else:
            lines.append("fails without its change: %s (%s)" % (name, where[name]))
    failing = any(v in ("passes", "not-run") for v in verdicts.values())
    lines.append("%d new tests checked, %s" % (len(names), "a new test passes or did not run without its change" if failing else "none passes without its change"))
    return (1 if failing else 0), verdicts, lines


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--base", required=True, help="the pull request's base commit or branch")
    parser.add_argument("--head", default="HEAD", help="the pull request's head commit")
    parser.add_argument("--solution", default=SOLUTION, help="solution path, relative to the repository root")
    args = parser.parse_args(argv)
    code, _, lines = check(REPO, args.base, args.head, args.solution, dotnet_test)
    print("\n".join(lines))
    return code


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
