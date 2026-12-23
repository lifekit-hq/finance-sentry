"""Tests for scripts/harness/check_new_tests_fail.py (#1615: a pull request's new tests must fail without their change).

Allowed case: a new test that fails when the production code is put back to the merge base passes the check.
Blocked case: a new test that still passes there is named and fails the check.
The end-to-end cases run the whole check on a real temporary git repository; the test run is a stand-in that reads the
production file in the scratch worktree, so the behaviour under test is the checker's own: which paths it reverts,
which tests it selects and how it reads the outcomes.

Run: tests/harness/run.sh
"""
import importlib.util
import os
import tempfile
import unittest

REPO = os.path.realpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
spec = importlib.util.spec_from_file_location(
    "check_new_tests_fail", os.path.join(REPO, "scripts", "harness", "check_new_tests_fail.py"))
check = importlib.util.module_from_spec(spec)
spec.loader.exec_module(check)

ADDED_DIFF = """diff --git a/backend/tests/Calc/CalcTests.cs b/backend/tests/Calc/CalcTests.cs
--- a/backend/tests/Calc/CalcTests.cs
+++ b/backend/tests/Calc/CalcTests.cs
@@ -0,0 +1,12 @@
+    [Theory]
+    [InlineData(1)]
+    public void Doubles(int x) => Assert.Equal(2 * x, Calc.Add(x, x));
+    [Fact] public void OneLine() { }
+    [Trait("area", "calc")]
+    [Fact]
+    public async Task Waits()
+    {
diff --git a/backend/src/Calc/Calc.cs b/backend/src/Calc/Calc.cs
--- a/backend/src/Calc/Calc.cs
+++ b/backend/src/Calc/Calc.cs
@@ -4 +4 @@
+    [Fact]
+    public void NotATest()
"""

TRX_HEAD = '<?xml version="1.0" encoding="utf-8"?>\n<TestRun xmlns="%s"><Results>%s</Results></TestRun>'
TRX_NS = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"
CALC_BASE = "namespace Calc;\npublic static class Calc\n{\n    public static int Add(int a, int b) => a - b;\n}\n"
CALC_HEAD = CALC_BASE.replace("a - b", "a + b")
TESTS_HEAD = (
    "using Xunit;\nnamespace Tests;\npublic class CalcTests\n{\n"
    "    [Fact]\n    public void ZeroPlusZero() => Assert.Equal(0, Calc.Add(0, 0));\n\n"
    "    [Fact]\n    public void AddsTwoPlusThree() => Assert.Equal(5, Calc.Add(2, 3));\n}\n"
)
TESTS_ADDS_ONLY = (
    "using Xunit;\nnamespace Tests;\npublic class CalcTests\n{\n"
    "    [Fact]\n    public void AddsTwoPlusThree() => Assert.Equal(5, Calc.Add(2, 3));\n}\n"
)
# Paths and lines PR #1654 changed: they were split from the new backend tests of PR #1653 to pass this check.
AUDIT_ROW = (
    "| 9 | Spent (tile) | `windowTotals` | `MoneyFlowStatisticsService` honest outflow | Overall spending in one place "
    "(§5, §7) | wrong (span differs from #3, #1573) | `HomeFlowFiguresKnownAnswerTests` `Home_Spent_Is474Usd_...` |\n"
)
DASHBOARD = "frontend/src/app/modules/bank-sync/store/dashboard/"
FIXTURES_TS = (
    "export function dashboardFor(fixture: Fixture, historyRange: HistoryRange = '3m') {\n"
    "  return TestBed.runInInjectionContext(() => dashboardComputed(build(fixture, historyRange)));\n}\n"
)
KNOWN_ANSWER_SPEC = (
    "import {dashboardFor} from './dashboard.computed.fixtures';\n\n"
    "describe('Home figures, known answers', () => {});\n"
)
GIT_ID = ["-c", "user.name=harness", "-c", "user.email=harness@example.invalid"]


def git(repo, *args):
    import subprocess
    return subprocess.run(["git", *GIT_ID, "-C", repo, *args], check=True, capture_output=True, text=True).stdout


def write(root, path, text):
    full = os.path.join(root, path)
    os.makedirs(os.path.dirname(full), exist_ok=True)
    with open(full, "w", encoding="utf-8") as fh:
        fh.write(text)


def make_repo(root, head_files):
    """main holds the base production file; branch pr adds head_files and is returned as head."""
    git(root, "init", "-q", "-b", "main")
    write(root, "backend/src/Calc/Calc.cs", CALC_BASE)
    git(root, "add", "-A")
    git(root, "commit", "-q", "-m", "base")
    git(root, "checkout", "-q", "-b", "pr")
    for path, text in head_files.items():
        write(root, path, text)
    git(root, "add", "-A")
    git(root, "commit", "-q", "-m", "head")
    return "main", "pr"


def fake_runner(tree, solution, names, results_dir):
    """Stands in for dotnet test: ZeroPlusZero passes with or without the change, AddsTwoPlusThree only with it."""
    with open(os.path.join(tree, "backend/src/Calc/Calc.cs"), encoding="utf-8") as fh:
        has_change = "a + b" in fh.read()
    rows, failed = [], False
    for name in names:
        ok = name == "ZeroPlusZero" or has_change
        failed = failed or not ok
        rows.append('<UnitTestResult testName="Tests.CalcTests.%s" outcome="%s"/>' % (name, "Passed" if ok else "Failed"))
    write_trx(results_dir, "results_calc.trx", rows)
    return (1 if failed else 0), "fake dotnet test"


def write_trx(results_dir, name, rows):
    write(results_dir, name, TRX_HEAD % (TRX_NS, "".join(rows)))


class ParseAddedTests(unittest.TestCase):
    def test_new_test_attributes_under_tests_are_found(self):
        self.assertEqual(
            check.parse_added_tests(ADDED_DIFF),
            [("backend/tests/Calc/CalcTests.cs", "Doubles"),
             ("backend/tests/Calc/CalcTests.cs", "OneLine"),
             ("backend/tests/Calc/CalcTests.cs", "Waits")])

    def test_production_file_attributes_are_not_tests(self):
        diff = "+++ b/backend/src/Calc/Calc.cs\n@@ -1 +1 @@\n+    [Fact]\n+    public void NotATest()\n"
        self.assertEqual(check.parse_added_tests(diff), [])


class ReadOutcomes(unittest.TestCase):
    def test_rows_of_one_test_and_outcomes_map_to_verdicts(self):
        rows = [
            '<UnitTestResult testName="Ns.Calc.Doubles(x: 1)" outcome="Passed"/>',
            '<UnitTestResult testName="Ns.Calc.Doubles(x: 2)" outcome="Failed"/>',
            '<UnitTestResult testName="Ns.Calc.Plain" outcome="Passed"/>',
            '<UnitTestResult testName="Ns.Calc.Skipped" outcome="NotExecuted"/>',
        ]
        found = check.outcomes(TRX_HEAD % (TRX_NS, "".join(rows)))
        self.assertEqual(check.verdict(found["Doubles"]), "fails")
        self.assertEqual(check.verdict(found["Plain"]), "passes")
        self.assertEqual(check.verdict(found["Skipped"]), "not-run")
        self.assertEqual(check.verdict(found.get("Missing", [])), "not-run")


class Check(unittest.TestCase):
    def test_blocked_case_test_passing_without_its_change_fails_the_check(self):
        with tempfile.TemporaryDirectory() as root:
            base, head = make_repo(root, {
                "backend/src/Calc/Calc.cs": CALC_HEAD,
                "backend/tests/Calc/CalcTests.cs": TESTS_HEAD,
            })
            code, verdicts, lines = check.check(root, base, head, "backend/FinanceSentry.sln", fake_runner)
        self.assertEqual(code, 1)
        self.assertEqual(verdicts, {"ZeroPlusZero": "passes", "AddsTwoPlusThree": "fails"})
        self.assertIn("passes without its change: ZeroPlusZero (backend/tests/Calc/CalcTests.cs)", lines)

    def test_allowed_case_test_failing_without_its_change_passes_the_check(self):
        with tempfile.TemporaryDirectory() as root:
            base, head = make_repo(root, {
                "backend/src/Calc/Calc.cs": CALC_HEAD,
                "backend/tests/Calc/CalcTests.cs": TESTS_ADDS_ONLY,
            })
            code, verdicts, _ = check.check(root, base, head, "backend/FinanceSentry.sln", fake_runner)
        self.assertEqual((code, verdicts), (0, {"AddsTwoPlusThree": "fails"}))

    def test_a_later_test_projects_results_do_not_hide_an_earlier_ones(self):
        def two_projects(tree, solution, names, results_dir):
            result = fake_runner(tree, solution, names, results_dir)
            write_trx(results_dir, "results_other.trx", [])
            return result
        with tempfile.TemporaryDirectory() as root:
            base, head = make_repo(root, {
                "backend/src/Calc/Calc.cs": CALC_HEAD,
                "backend/tests/Calc/CalcTests.cs": TESTS_ADDS_ONLY,
            })
            code, verdicts, _ = check.check(root, base, head, "backend/FinanceSentry.sln", two_projects)
        self.assertEqual((code, verdicts), (0, {"AddsTwoPlusThree": "fails"}))

    def test_project_that_does_not_compile_is_build_broken_beside_one_that_ran(self):
        # PR #1655: the unit project needed new types, the integration project built and ran its own test.
        def one_project_broken(tree, solution, names, results_dir):
            write_trx(results_dir, "results_db.trx",
                      ['<UnitTestResult testName="Db.UndoTests.UndoDropsTheTable" outcome="Failed"/>'])
            return 1, ("  Db -> /src/backend/tests/Db/bin/Release/net10.0/Db.dll\n"
                       "CalcTests.cs(6,49): error CS0246: The type 'Wallet' could not be found [Calc.csproj]\n")
        undo = "public class UndoTests\n{\n    [Fact]\n    public void UndoDropsTheTable() { }\n}\n"
        with tempfile.TemporaryDirectory() as root:
            base, head = make_repo(root, {
                "backend/src/Calc/Calc.cs": CALC_HEAD,
                "backend/tests/Calc/CalcTests.cs": TESTS_ADDS_ONLY,
                "backend/tests/Db/UndoTests.cs": undo,
            })
            code, verdicts, _ = check.check(root, base, head, "backend/FinanceSentry.sln", one_project_broken)
        self.assertEqual((code, verdicts), (0, {"AddsTwoPlusThree": "build-broken", "UndoDropsTheTable": "fails"}))

    def test_test_missing_from_a_project_that_built_still_fails_the_check(self):
        def built_but_silent(tree, solution, names, results_dir):
            write_trx(results_dir, "results_calc.trx", [])
            return 1, ("  Calc -> /src/backend/tests/Calc/bin/Release/net10.0/Calc.dll\n"
                       "OtherTests.cs(3,9): error CS0103: The name 'Wallet' does not exist [Other.csproj]\n")
        with tempfile.TemporaryDirectory() as root:
            base, head = make_repo(root, {
                "backend/src/Calc/Calc.cs": CALC_HEAD,
                "backend/tests/Calc/CalcTests.cs": TESTS_ADDS_ONLY,
            })
            code, verdicts, _ = check.check(root, base, head, "backend/FinanceSentry.sln", built_but_silent)
        self.assertEqual((code, verdicts), (1, {"AddsTwoPlusThree": "not-run"}))

    def test_no_production_change_has_nothing_to_put_back(self):
        with tempfile.TemporaryDirectory() as root:
            base, head = make_repo(root, {"backend/tests/Calc/CalcTests.cs": TESTS_HEAD})
            code, verdicts, lines = check.check(root, base, head, "backend/FinanceSentry.sln", fake_runner)
        self.assertEqual((code, verdicts), (0, {}))
        self.assertTrue(lines[0].startswith("no production change"))

    def test_docs_and_frontend_files_beside_new_tests_have_nothing_to_put_back(self):
        # PR #1653 and #1654 were planned as one change. The check put the doc and frontend files back as backend
        # code, so the new backend tests, which cover code already on main, passed there and failed it.
        with tempfile.TemporaryDirectory() as root:
            base, head = make_repo(root, {
                "backend/tests/Calc/CalcTests.cs": TESTS_HEAD,
                "docs/audits/calculation-audit-2026-12.md": AUDIT_ROW,
                DASHBOARD + "dashboard.computed.fixtures.ts": FIXTURES_TS,
                DASHBOARD + "dashboard.computed.known-answer.spec.ts": KNOWN_ANSWER_SPEC,
            })
            code, verdicts, lines = check.check(root, base, head, "backend/FinanceSentry.sln", fake_runner)
        self.assertEqual((code, verdicts), (0, {}))
        self.assertTrue(lines[0].startswith("no backend change to put back"))

    def test_compile_error_without_its_change_is_named_and_does_not_fail(self):
        def broken(tree, solution, names, results_dir):
            return 1, "error CS0103: The name 'Wallet' does not exist in the current context"
        with tempfile.TemporaryDirectory() as root:
            base, head = make_repo(root, {
                "backend/src/Calc/Calc.cs": CALC_HEAD,
                "backend/tests/Calc/CalcTests.cs": TESTS_HEAD,
            })
            code, verdicts, lines = check.check(root, base, head, "backend/FinanceSentry.sln", broken)
        self.assertEqual(code, 0)
        self.assertEqual(set(verdicts.values()), {"build-broken"})
        self.assertTrue(any(line.startswith("does not compile without its change") for line in lines))

    def test_deleted_test_project_is_back_so_the_base_solution_loads_but_a_file_deleted_from_a_kept_project_is_not(self):
        # The check failed on a change that deleted a test project: the solution file put back to base still listed it.
        seen = {}

        def reads_tree(tree, solution, names, results_dir):
            seen["project"] = os.path.exists(os.path.join(tree, "backend/tests/Old/Old.csproj"))
            seen["its_file"] = os.path.exists(os.path.join(tree, "backend/tests/Old/OldTests.cs"))
            seen["kept_project_file"] = os.path.exists(os.path.join(tree, "backend/tests/Calc/Helper.cs"))
            return fake_runner(tree, solution, names, results_dir)
        with tempfile.TemporaryDirectory() as root:
            git(root, "init", "-q", "-b", "main")
            write(root, "backend/src/Calc/Calc.cs", CALC_BASE)
            write(root, "backend/tests/Old/Old.csproj", "<Project />\n")
            write(root, "backend/tests/Old/OldTests.cs", "class OldTests {}\n")
            write(root, "backend/tests/Calc/Calc.Tests.csproj", "<Project />\n")
            write(root, "backend/tests/Calc/Helper.cs", "class Helper {}\n")
            git(root, "add", "-A")
            git(root, "commit", "-q", "-m", "base")
            git(root, "checkout", "-q", "-b", "pr")
            git(root, "rm", "-q", "-r", "backend/tests/Old", "backend/tests/Calc/Helper.cs")
            write(root, "backend/src/Calc/Calc.cs", CALC_HEAD)
            write(root, "backend/tests/Calc/CalcTests.cs", TESTS_ADDS_ONLY)
            git(root, "add", "-A")
            git(root, "commit", "-q", "-m", "head")
            code, verdicts, _ = check.check(root, "main", "pr", "backend/FinanceSentry.sln", reads_tree)
        self.assertEqual((code, verdicts), (0, {"AddsTwoPlusThree": "fails"}))
        self.assertEqual(seen, {"project": True, "its_file": True, "kept_project_file": False})

    def test_run_that_stops_for_another_reason_fails_the_check(self):
        def unrestorable(tree, solution, names, results_dir):
            return 1, "error NU1101: Unable to find package Xunit"
        with tempfile.TemporaryDirectory() as root:
            base, head = make_repo(root, {
                "backend/src/Calc/Calc.cs": CALC_HEAD,
                "backend/tests/Calc/CalcTests.cs": TESTS_HEAD,
            })
            code, verdicts, lines = check.check(root, base, head, "backend/FinanceSentry.sln", unrestorable)
        self.assertEqual((code, verdicts), (1, {}))
        self.assertIn("NU1101", lines[0])


if __name__ == "__main__":
    unittest.main()
