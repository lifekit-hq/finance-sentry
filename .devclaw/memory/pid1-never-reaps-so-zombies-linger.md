# PID 1 in the devclaw sandbox never reaps, so a killed orphan stays visible forever

The container's PID 1 is `devclaw-mcp`, an application that never calls `wait()`. When a process group
is SIGKILL-ed, anything it contained that outlived its parent is reparented to PID 1 and stays in state
`Z`: on a host whose init reaps (a CI runner, systemd) that lasts microseconds, here it lasts for the
life of the container.

`os.kill(pid, 0)` succeeds for a zombie — the pid still exists — so a liveness probe built on it alone
reports a process the kernel has already killed as still running. That cost a session: it read as a bug
in the Stop hook's `os.killpg` (`tests/harness/test_hooks.py` "grandchild survived the timeout", red here
and green in CI), and was recorded for two sessions as an unexplained environmental red. The hook was
always correct. `tests/harness/test_hooks.py::is_running` is the fix and the pattern to copy: read
`/proc/<pid>/stat` and treat `Z` as dead. Its own `LivenessProbeTests` pin all three states.

Anything else that waits for a process to disappear in this sandbox (a test, a script, a health check)
needs the same treatment; a plain signal-0 poll will hang or fail there and nowhere else.
