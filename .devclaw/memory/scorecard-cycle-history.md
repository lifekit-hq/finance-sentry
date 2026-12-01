# A retire condition is decided over the scorecard's archived cycles, not its summary block

`docs/harness/scorecard.html` holds two records. The `<script type="application/json" id="summary">`
block is the **latest reading** and is overwritten by every `attribution.py --embed-into` run, so
nothing in it survives the next run. The `/* cycles:begin */ const CYCLES = [...] /* cycles:end */`
block is the **cycle history**: one condensed reading per cycle, pure JSON so the script can extend it
without a JS parser, capped at the last `MAX_CYCLES`. Only `--archive-cycle` writes it.

Every mechanism's retire condition in the harness plan reads "for two consecutive cycles", so the page
computes its retire status from the history alone. Three outcomes, in priority order: a cycle that
cannot answer makes the condition **not measurable** (never a default "quiet"), a cycle in which the
condition failed keeps the mechanism **in force**, and only two clean cycles in a row make it a
**prune candidate** — for a human to act on, never automatically.

Consequences when you touch this:

- A reading only becomes a cycle if the runner passes `--archive-cycle`. A cycle run without it is
  lost the moment the next run embeds, which is how cycle 1's review rounds and recurrence were lost
  (they existed only in a truncated issue comment). An `--embed-into` run without `--archive-cycle`
  now warns on stderr that it recorded nothing, so do not read a silent re-run as an archived one.
  See [[hook-log-is-per-worktree]] for the related trap one level down: an unread hook log is not a
  quiet one.
- `null` in a cycle record means "this cycle did not record that field" and must decide nothing.
  Rendering it as `0` would retire a working mechanism.
- A cycle that read only some of its hook-log trees (`hooks.sources_absent` > 0) is as unreadable as one
  that read none: the surviving log's zero is a lower bound. A record carrying `superseded_by` (the same
  window re-read by a later cycle) is skipped, so two readings of one window never count as two cycles.
- A retire condition phrased against something the summary does not emit (the 2026-11-16 taxonomy has
  no money or warning defect class) renders as not measurable *forever* — a dead edge in the outer
  loop. Fix the condition's wording or the taxonomy; do not let it read as quiet.
