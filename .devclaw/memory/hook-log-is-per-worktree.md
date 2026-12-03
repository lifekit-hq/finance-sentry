# The Claude Code hook log is gitignored and written per working tree

`.claude/hooks/hooklib.py` appends every hook decision to `$FS_HOOK_LOG`, defaulting to
`<repo root>/.claude/hooks.log.jsonl`, where the repo root is resolved from the hook file's own
location. A run in a git worktree therefore writes its own log inside that worktree, and the path is
gitignored, so the log never travels with the branch and is gone when the worktree is removed.

Consequences for anything that reads it — `scripts/harness/attribution.py` above all, which measures
hook fires per mechanism for the outer-loop scorecard. Both are now mechanised there, so read the
script rather than re-deriving this:

- A cycle has to be handed *every* log it means to cover (`--hooks-log` is repeatable); one path is
  one working tree, not one project. The flag defaults to this repo tree's log
  (`attribution.DEFAULT_HOOKS_LOG`), never to nothing.
- An absent log is the normal case, not an anomaly. "No fires" and "never measured" are different
  facts, and every mechanism's retire condition on `docs/harness/scorecard.html` is phrased as *no
  fires for two consecutive cycles* — so conflating them retires a mechanism that is working. The
  summary therefore carries `hooks.measured` and `hooks.sources` (path, present, lines), and the page
  renders "not measured" instead of 0 for an unmeasured cycle.
