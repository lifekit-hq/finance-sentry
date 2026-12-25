#!/usr/bin/env python3
"""Checks that a pull request's new backend tests fail when its production code is put back to the merge base (#1615).

A new test that still passes without the change it covers does not guard that change. The check takes each test
the diff adds under backend/tests (an attribute named Fact or Theory or ending in either, such as DockerRequiredFact,
with whatever comments or attributes stand between it and its method), checks out the head in a scratch worktree,
returns every non-test path to its state at the merge base and runs those tests. A test that passes there is named
and the check exits 1. A test that fails there is the intended result. A test that does not compile without the
change is named as build-broken: it cannot show anything about behaviour, so it does not fail the check. A test that
never ran fails the check, and so does a test run that stopped for a reason other than a compile error (a restore
failure, say).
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
# xunit discovers a method by FactAttribute or a subclass of it, whose names end in Fact or Theory by convention
# ([DockerRequiredFact]). Test and TestMethod are NUnit's and MSTest's.
TEST_ATTRIBUTE = re.compile(r"(?:\w+\.)*(?:\w*(?:Fact|Theory)|Test|TestMethod)(?:Attribute)?")
IDENTIFIER = re.compile(r"@?[^\W\d]\w*")
NUMBER = re.compile(r"\d[\w.]*")
STRING_START = re.compile(r'(\$*)(@?)(\$*)"')
QUOTES = re.compile(r'"+')
# An attribute section starts a declaration, so it follows one of these tokens; a '[' after anything else is an
# indexer or a collection expression.
BEFORE_ATTRIBUTE = {None, "{", "}", ";", "]"}
OPENERS, CLOSERS = {"[", "(", "{"}, {"]", ")", "}"}
NOT_A_SIGNATURE = {"{", "}", ";", "=", "[", "]", ")"}
COMPILE_ERROR = re.compile(r"error CS\d+")
TRX_NS = "{http://microsoft.com/schemas/VisualStudio/TeamTest/2010}"
FAILED_OUTCOMES = {"Failed", "Error", "Timeout", "Aborted"}


def git(repo, *args):
    return subprocess.run(["git", "-C", repo, *args], check=True, capture_output=True, text=True).stdout


def parse_added_tests(diff_text):
    """(path, method) for each test a unified diff adds under TEST_ROOT.

    A test is added when one run of added lines holds both its test attribute and its method's name. Each run is
    read as C# code, so whatever stands between the attribute and the method is passed over: comment and blank
    lines, preprocessor lines, more attribute sections such as [Trait] and [InlineData] rows, and attribute
    arguments over several lines. A name inside a comment or an attribute argument is never taken as the method.
    """
    found = []
    path = None
    in_header = True
    run = []

    def end_run():
        found.extend((path, name) for name in _test_methods(_tokens("\n".join(run))))
        run.clear()

    for line in diff_text.splitlines():
        if line.startswith("diff --git"):
            end_run()
            path, in_header = None, True
        elif in_header and line.startswith("+++ "):
            path = line[6:] if line.startswith("+++ b/") else None
        elif line.startswith("@@"):
            end_run()
            in_header = False
        elif not in_header and line.startswith("+"):
            run.append(line[1:])
        else:
            end_run()
    end_run()
    return [(p, n) for p, n in found if p and p.startswith(TEST_ROOT) and p.endswith(".cs")]


def _tokens(text):
    """The code tokens of C# text. Comments and preprocessor lines are dropped; a string or char literal is one '"'."""
    tokens = []
    i, n = 0, len(text)
    line_start = True
    while i < n:
        c = text[i]
        if c == "\n":
            line_start, i = True, i + 1
        elif c.isspace():
            i += 1
        elif (c == "#" and line_start) or text.startswith("//", i):
            end = text.find("\n", i)
            i = n if end < 0 else end
        elif text.startswith("/*", i):
            end = text.find("*/", i + 2)
            i, line_start = (n if end < 0 else end + 2), False
        else:
            line_start = False
            if c == "'":
                i = _skip_char(text, i)
                tokens.append('"')
            elif STRING_START.match(text, i):
                i = _skip_string(text, i)
                tokens.append('"')
            else:
                word = IDENTIFIER.match(text, i) or NUMBER.match(text, i)
                tokens.append(word.group() if word else c)
                i = word.end() if word else i + 1
    return tokens


def _skip_char(text, i):
    """The index after the char literal that opens at text[i]."""
    j = i + 1
    while j < len(text):
        if text[j] == "\\":
            j += 2
        elif text[j] == "'":
            return j + 1
        elif text[j] == "\n":
            return j
        else:
            j += 1
    return len(text)


def _skip_string(text, i):
    """The index after the string literal that opens at text[i]: regular, verbatim, interpolated or raw.

    A regular string cannot hold a line break, so one left open by a mistyped line ends at the line's end and the
    rest of the code still reads.
    """
    prefix = STRING_START.match(text, i)
    verbatim = prefix.group(2) == "@"
    interpolated = "$" in prefix.group(1) + prefix.group(3)
    q = prefix.end() - 1
    quotes = QUOTES.match(text, q).end() - q
    if not verbatim and quotes >= 3:
        end = text.find('"' * quotes, q + quotes)
        return len(text) if end < 0 else end + quotes
    j = q + 1
    while j < len(text):
        c = text[j]
        if verbatim and c == '"':
            if not text.startswith('""', j):
                return j + 1
            j += 2
        elif not verbatim and c == "\\":
            j += 2
        elif not verbatim and c in '"\n':
            return j + 1 if c == '"' else j
        elif interpolated and c == "{":
            j = j + 2 if text.startswith("{{", j) else _skip_hole(text, j + 1, not verbatim)
        else:
            j += 1
    return len(text)


def _skip_hole(text, j, one_line):
    """The index after the interpolation hole whose code starts at text[j], skipping strings nested in it."""
    depth = 1
    while j < len(text):
        c = text[j]
        if c == "'":
            j = _skip_char(text, j)
        elif STRING_START.match(text, j):
            j = _skip_string(text, j)
        elif c == "\n" and one_line:
            return j
        else:
            depth += {"{": 1, "}": -1}.get(c, 0)
            j += 1
            if depth == 0:
                return j
    return len(text)


def _test_methods(tokens):
    """The name of each method in tokens that carries a test attribute."""
    found = []
    i, before = 0, None
    while i < len(tokens):
        if tokens[i] == "[" and before in BEFORE_ATTRIBUTE:
            is_test = False
            while i < len(tokens) and tokens[i] == "[":
                i, names = _attribute_section(tokens, i)
                is_test = is_test or any(_is_test_attribute(name) for name in names)
            name = _method_name(tokens, i) if is_test else None
            if name:
                found.append(name)
            before = "]"
        else:
            before = tokens[i]
            i += 1
    return found


def _attribute_section(tokens, i):
    """(index after the section, its attribute names) for the attribute section that opens at tokens[i]."""
    names, name, in_arguments, depth = [], [], False, 0
    for j in range(i, len(tokens)):
        t = tokens[j]
        if t in OPENERS:
            depth += 1
            in_arguments = in_arguments or (depth == 2 and t == "(")
        elif t in CLOSERS:
            depth -= 1
            if depth == 0:
                names.append("".join(name))
                return j + 1, names
        elif depth == 1 and t == ",":
            names.append("".join(name))
            name, in_arguments = [], False
        elif depth == 1 and not in_arguments:
            name.append(t)
    names.append("".join(name))
    return len(tokens), names


def _is_test_attribute(name):
    """Whether an attribute name, with any target ('method:') and alias ('global::') taken off, is a test's."""
    name = re.sub(r"^\w+:(?!:)", "", name).rsplit("::", 1)[-1]
    return TEST_ATTRIBUTE.fullmatch(name) is not None


def _method_name(tokens, i):
    """The name of the method declared from tokens[i], or None when something other than a method follows."""
    for j in range(i, len(tokens)):
        if tokens[j] == "(":
            k = j - 1
            if k >= i and tokens[k] == ">":
                depth = 0
                while k >= i:
                    depth += {">": 1, "<": -1}.get(tokens[k], 0)
                    k -= 1
                    if depth == 0:
                        break
            return tokens[k].lstrip("@") if k >= i and IDENTIFIER.fullmatch(tokens[k]) else None
        if tokens[j] in NOT_A_SIGNATURE:
            return None
    return None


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
