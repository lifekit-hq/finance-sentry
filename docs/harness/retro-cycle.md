# Retro on a scorecard cycle

Judgement half of the outer loop ([#1472](https://github.com/lifekit-hq/finance-sentry/issues/1472), [#1583](https://github.com/lifekit-hq/finance-sentry/issues/1583), [#1591](https://github.com/lifekit-hq/finance-sentry/issues/1591)). The script counts; the `retro` skill reads the findings and proposes the mechanism; `fleet-policy decide` files it. Done when every class a cycle found has a decision in [`cycle-decisions.json`](cycle-decisions.json).

Cycle numbers are the scorecard's. Its cycle 1 is superseded, so #1591's "cycle 1" (20 runs, 23 findings) is scorecard cycle 2, and "cycle 2" is scorecard cycle 3.

## Steps

1. Archive the cycle: `scripts/harness/attribution.py --since-ts EPOCH --window 20 --hooks-log ... --embed-into docs/harness/scorecard.html --archive-cycle` (the command on the page).
2. Write the packet with the same flags plus `--retro-out PATH`. It holds finding text, so the script refuses a path inside the repo. Use a scratch directory.
3. Run `retro` over the packet. It reads the repo's own check command first, so a check that exists but is unwired is the finding.
4. For each class seen in two or more runs, write one mechanism issue (body below). A class seen in one run is a `watch`. A mechanism the cycle shows to be dead weight is a `prune`.
5. File each issue through `fleet-policy decide` on rows M7 and M10 (`fleet-policy decide --help`). A fleet-wide rule is not decided there: it goes to the owner as a call.
6. Record each outcome in `cycle-decisions.json` and run `scripts/harness/check_cycle_decisions.py --cycle N`. It exits 1 and names every class with no decision or an incomplete one.

## Which mechanism

Classify the violation first, as `retro` does.

- Mechanical (a fixed pattern, banned API, import shape, file location): `kind: check`. A lint rule, test, hook or CI job, lowest enforcing rung first (see the ladder in the harness plan). Never prose.
- Judgement (cross-file consistency, "matches the surrounding style"): `kind: standard` (reviewer rule) or `kind: pointer` (an AGENTS.md pointer to a doc; AGENTS.md stays a table of contents).
- Fleet-wide (it changes a rule every project follows): `kind: fleet-rule`. Out of scope for decide per the 2026-11-01 rule-book freeze; `owner_call` names the call.

The checker enforces the pairing: `mechanical: true` takes a check, `mechanical: false` never does.

## Mechanism issue body

```
## What
<the mechanism, one sentence; the class and cycle it answers>

## Measured class
<class, findings, runs seen in, owner split, from the packet>

## Acceptance
- [ ] <blocked case and allowed case, as CI or the harness tests run them>

## Retire condition
<what the scorecard reads to prune it, phrased over two consecutive cycles>
```

## `cycle-decisions.json`

A class holds one entry, or a list when it needs mechanisms of different kinds.

```json
{ "cycles": { "3": { "classes": {
  "docs": { "outcome": "mechanism", "kind": "check", "mechanical": true,
            "issue": "#1600", "decide": "<decide id>", "rows": ["M7", "M10"] },
  "scope": { "outcome": "watch", "runs": 1, "why": "one run" },
  "style": { "outcome": "prune", "what": "<mechanism retired>", "why": "<its retire condition>", "issue": "#1601" }
} } } }
```
