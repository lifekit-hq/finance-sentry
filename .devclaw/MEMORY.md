# Repo memory

One durable fact per file under `memory/`. Open a fact when its hook bears on your task.

- [An MCP tool failure only reaches the caller if it is an McpException](memory/mcp-tool-errors-need-mcpexception.md) — the SDK hides every other exception behind a blanket string; one filter already fixes it host-wide.
- [No Postgres and no Docker in the sandbox](memory/no-postgres-in-the-sandbox.md) — DB-backed tests skip locally, so EF mapping and migration changes are only proven in CI.
- [A module's repositories share one scoped DbContext](memory/shared-scoped-dbcontext-unit-of-work.md) — a bare SaveChangesAsync commits (and re-throws) other components' pending work.
- [EDGAR fundamentals arrive as one fact per (period end, fiscal period)](memory/edgar-facts-one-per-period-end.md) — the year-to-date figure is collapsed away and income-statement facts carry no PeriodStart.
- [The Claude Code hook log is gitignored and written per working tree](memory/hook-log-is-per-worktree.md) — hand the attribution script every log it should cover; "no fires" and "never measured" are different facts.
- [PID 1 in the devclaw sandbox never reaps, so a killed orphan stays visible forever](memory/pid1-never-reaps-so-zombies-linger.md) — `os.kill(pid, 0)` says yes to a zombie, and ~4,200 stale `/proc` entries make any process-table walk cost seconds.
- [A retire condition is decided over the scorecard's archived cycles](memory/scorecard-cycle-history.md) — the summary block is overwritten every run; only `--archive-cycle` makes a reading a cycle.
