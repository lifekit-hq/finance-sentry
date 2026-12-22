"""Tests for .github/scripts/check-test-inputs.sh: Backend CI fails when its test run opened a tracked file that
.github/scripts/changed-areas.sh keeps out of the backend area, since a pull request changing only that file would
skip the tests that read it.

Allowed case: a trace whose repository reads all sit in the backend area passes.
Blocked case: a trace that also read a file outside the backend area fails and names that file.
Blind case: a trace with no tracked file in it fails, since the check could not have seen what the tests read.
The trace lines are strace output of Backend CI's test run (run 50937261682), moved from the runner's checkout to
this one. No backend test reads a frontend file, so the blocked case's read is one of those lines with its path
changed to frontend/package.json.

Run: tests/harness/run.sh
"""
import os
import subprocess
import tempfile
import unittest

REPO = os.path.realpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
CHECK = os.path.join(REPO, ".github", "scripts", "check-test-inputs.sh")
RUNNER = "/home/runner/work/finance-sentry/finance-sentry"
MCP_BIN = RUNNER + "/backend/tests/FinanceSentry.Mcp.Tests/bin/Release/net10.0"


def opened(pid, cwd, path, flags, fd):
    return '%d  openat(AT_FDCWD<%s>, "%s", %s) = %d<%s>\n' % (pid, cwd, path, flags, fd, path)


OUTSIDE_REPO = [
    opened(4630, RUNNER, "/usr/share/dotnet/shared/Microsoft.NETCore.App/10.0.16/System.Private.CoreLib.dll",
           "O_RDONLY", 12),
]
UNTRACKED = [
    opened(4810, RUNNER + "/backend/tests/FinanceSentry.Modules.Research.Tests",
           RUNNER + "/TestResults/_runnervmee2he_2026-12-22_00_43_12_net10.0.trx",
           "O_RDWR|O_CREAT|O_EXCL|O_CLOEXEC, 0666", 135),
]
BACKEND_READS = [
    opened(4630, RUNNER, RUNNER + "/global.json", "O_RDONLY", 3),
    opened(5507, MCP_BIN, RUNNER + "/backend/src/FinanceSentry.API/appsettings.json", "O_RDONLY|O_CLOEXEC", 298),
    opened(5507, MCP_BIN, RUNNER + "/agent/ledger/persona.core.md", "O_RDONLY|O_CLOEXEC", 371),
]
FRONTEND_READ = [opened(5507, MCP_BIN, RUNNER + "/frontend/package.json", "O_RDONLY|O_CLOEXEC", 372)]


class CheckTestInputs(unittest.TestCase):
    def run_check(self, lines):
        with tempfile.NamedTemporaryFile("w", suffix=".log", delete=False) as fh:
            fh.write("".join(lines).replace(RUNNER, REPO))
        self.addCleanup(os.remove, fh.name)
        return subprocess.run(["bash", CHECK, fh.name, "backend", "backend-ci.yml"], cwd=REPO,
                              capture_output=True, text=True)

    def test_reads_in_the_backend_area_pass(self):
        r = self.run_check(OUTSIDE_REPO + UNTRACKED + BACKEND_READS)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertIn("the tests opened 3 tracked files", r.stdout)

    def test_a_read_outside_the_backend_area_fails_and_is_named(self):
        r = self.run_check(OUTSIDE_REPO + BACKEND_READS + FRONTEND_READ)
        self.assertEqual(r.returncode, 1, r.stdout + r.stderr)
        named = r.stdout.split("Put each in the backend area there:", 1)[1].split()
        self.assertEqual(named, ["frontend/package.json"])

    def test_a_trace_with_no_tracked_file_fails(self):
        r = self.run_check(OUTSIDE_REPO + UNTRACKED)
        self.assertEqual(r.returncode, 1, r.stdout + r.stderr)
        self.assertIn("the trace names no tracked file", r.stderr)


if __name__ == "__main__":
    unittest.main()
