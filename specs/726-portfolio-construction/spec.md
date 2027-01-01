# Feature Specification: Portfolio Construction

**Feature Branch**: `feat/726-portfolio-construction` (build); this spec lands on `fm/fs-726-spec`

**Created**: 2026-10-07

**Status**: Draft; open questions OQ-1..OQ-10 closed by the owner on 2026-10-07 (see [Decisions](#decisions-formerly-open-questions)).
The verdict-only slice of US2 was built on 2026-10-15 by the owner's call (see
[Build status](#build-status-verdict-only-slice)); the ranked universe screen with suggested weights was built on
2026-11-05 (see [Build status: universe screen](#build-status-universe-screen-and-constructor-slice)); the rest
is planned.

**GitHub Issue**: #726

**Amends**: [019 Opportunity Scanner](../019-opportunity-scanner/spec.md), FR-007 (scope narrowed; see
[Amendment to 019](#amendment-to-019))

**Also owns**: the 4-axis scorecard visual (fs-825 ruling C3a, 2026-10-05: per-axis strip, designed in this
spec, built after it; #824 hosts it in the dossier header)

## Build status: verdict-only slice

The owner's call on 2026-10-15 ("3. a") built only the verdict part of US2: a deterministic one-word verdict
from the four axes, with its full drill-down, on the asset dossier page and on the recommendation card. No new
module, no universe screen, no construction and no gap mode. The scorecard is computed at read time by the
unchanged 019 scorers (`ScorecardComposer`, shared with candidate scoring) plus the valuation snapshot; nothing
new is stored and there is no migration.

| Requirement | Status in this slice | Where |
|---|---|---|
| FR-002 | Covered for the single-symbol read: one `ScorecardComposer` feeds both candidate scoring and the scorecard. | `Domain/Scoring/ScorecardComposer.cs` |
| FR-004 | Covered: valuation is raw facts (trailing P/E, own average, premium, forward P/E, price, target). | `ScorecardValuationAxis` |
| FR-005 | Covered: one word per scorecard from an ordered rule table; deterministic. | `Domain/Scoring/VerdictRules.cs`, `VerdictRulesTests` |
| FR-006 | Covered: the whole table, the rules version and the fired rule travel in every payload and are tabled below. | `VerdictDto`, [Verdict rule table v2](#verdict-rule-table-v2), superseded by rules version 3 (ETF rules version 2) in the finance framework's verdict section |
| FR-007 / 019 FR-007 amendment | Covered: the word is categorical; no composite, weighted or rank field exists (contract test). | `ScorecardReaderTests.Scorecard_CarriesNoCompositeNumber` |
| FR-008 | Covered: every null axis has an explicit rule; a comparison against a missing axis is never met. | rules `no_axis_data`, `business_unread`, `price_unread` (rules v3; v2 ids were `not_enough_data`, `buy_fundamentals_missing`, `weak_trend_business_unread`) |
| FR-009 | Partial: four per-axis rows, each expandable to its evidence, no radar or single shape. Not yet the lifekit chip strip. | `fns-scorecard-verdict` |
| FR-010 | Partial: one shared component used on both surfaces; composed from `cmn-tag` and native disclosure, no new primitive. Lifting it into lifekit-common is a follow-up. | `shared/components/scorecard-verdict/` |
| FR-011 | Covered: raw beside adjusted, the verdict reads adjusted, and the drill-down names which value the rules read (raw when there is no regime reading). | `ScorecardStructureAxis`, `VerdictDto.StructureBasis` |
| FR-021 | Partial: the single scorecard read is `GET /api/v1/research/scorecards/{symbol}`; the dossier payload carries it too. No MCP read of the scorecard or verdict exists in this slice; adding `get_scorecard` is a follow-up. The universe, construction and gap reads are not built. | `ScorecardsController` |
| FR-023 | Not applied: the owner's call ships the verdict on two existing surfaces, so it is not behind a flag. | - |
| OQ-3 | Covered: `STRONG BUY / BUY / WAIT / AVOID` plus `NOT SCORED`. | `VerdictWord` |
| OQ-4 | Covered: ordered decision list, first match wins, thresholds in configuration (`Verdict` section). | `VerdictOptions` |
| OQ-8 | Covered: structure thresholds apply to the regime-adjusted score. | `ScorecardReader` |
| SC-002 | Covered on a synthetic calibration fixture: every row re-derives its word from the published conditions, and every rule fires for at least one row. | `VerdictRulesTests` |
| SC-003 | Covered for the scorecard payload. | `ScorecardReaderTests` |

Not built here (follow-ups, each still under #726): US1 (ranked universe screen and universe scorecards,
FR-001/FR-003), US3 (archetype constructor, a new module, FR-012..FR-018), US4 (gap mode, FR-019/FR-020), FR-022,
suggested weights, the lifekit-common axis strip (FR-009/FR-010, SC-006 baselines), calibration of the verdict
thresholds against stored `CandidateScore` rows (they carry no valuation premium, so the slice calibrates on a
synthetic fixture), and the FR-023 flag. Nothing in the slice places a trade.

## Build status: universe screen and constructor slice

Built 2026-11-05 after the owner approved the queued items ("lets implement them"). It is the first vertical part
of US1 + US3: a ranked universe screen with the verdict and a suggested weight per name, reusing the scorecard,
IPS and Risk modules unchanged. Verdicts stay owner-only: the endpoint is `GET /api/v1/portfolio-construction/universe`
behind `ai.use`, pinned in `RoleFeatureMatrixTests`. There is no migration and no stored state: scorecards are read
at request time through Research's published `IScorecardSnapshotReader` port (the same `GetScorecardQuery` the dossier
uses, so a row can never disagree with the dossier) and cached per symbol for 30 minutes (`ScorecardCacheMinutes`; a
failed read is never cached). The new module `FinanceSentry.Modules.PortfolioConstruction` reaches other modules only
through its own ports (`Domain/Ports`), implemented in `FinanceSentry.Integration` over Research's
`IScorecardSnapshotReader`, `IIpsAllocationReader` and `IIpsExclusionsReader` ports, Risk's `IRiskLimitsReader`, and
the brokerage holdings reader.

| Requirement | Status in this slice | Where |
|---|---|---|
| FR-001 | Partial: the universe is built per request from the viewer's holdings, watchlist and the coverage universe (`ICoverageUniverseReader`, `docs/coverage-universe.md`; there is no hard-coded list any more), and one scorecard per symbol is shared through the cache; it is not yet a persisted shared scoring run. | `GetUniverseScreenQuery`, `ResearchUniverseScorecardAdapter` |
| FR-002 | Covered: rows come from the existing scorecard read; no parallel formula. | `IScorecardSnapshotReader` |
| FR-003 | Covered: the universe is capped (`MaxUniverseSize`, 40) and no index-wide structure scan runs. Shortlist members (OQ-1) are not included. | `PortfolioConstructionOptions` |
| FR-012 | Covered: archetypes `growth` and `balanced` are configuration (gate per axis, ordering, name count, cap, sleeves, cash floor); a list or dictionary a configured archetype names replaces the shipped one rather than merging into it. | `Archetype`, `PortfolioConstructionOptions` |
| FR-013 | Covered: pure, deterministic constructor (gate, lexicographic order, top N, equal weight, cap, remainder to cash), property-tested. | `PortfolioConstructor` |
| FR-014 | Covered: the stricter of archetype and risk-rule position cap / cash floor is applied, and each limit shows its source ("archetype default", "your risk rules", "your IPS"). | `PortfolioConstructor`, `ConstructionPolicyAdapter` |
| FR-015 | Covered: IPS exclusions are honoured by ticker, sector or industry (exact name, any case; sector and industry come from the Yahoo profile the scorecard's valuation read already returns, shown on each row, computed on read and stored nowhere); an entry matching no ticker, sector or industry in the universe is named in a note, and scored equities with no sector from the source are named when an exclusion could apply to them; IPS sleeve targets set the sleeve weights (a shortfall under 100% goes to cash, over 100% refuses, OQ-10). | `PortfolioConstructor` |
| FR-016 | Covered: every name carries a reason (gate, verdict, rank, weight and cap), and the row opens into the fired rule and rules version. | `UniverseRowDto.Reason` |
| FR-007 / FR-008 | Covered: no composite number; a missing axis reads "no data" and fails its gate. | `UniverseScreenResult` shape test |
| FR-017 | Not built: the constructor enforces the position cap and cash floor by construction, but the proposed book is not run through Risk's evaluator (`IProposedBookEvaluator`). | - |
| FR-018 | Covered: nothing is created or placed. | - |
| FR-021 | Partial: the screen has a REST read; no MCP tool yet. Gap mode has both: `GET /api/v1/portfolio-construction/gap` and the `get_portfolio_gap` MCP tool. | `PortfolioConstructionController`, `GetPortfolioGapTool` |
| FR-022 / OQ-7 | Not built: the archetype is a request parameter (default from configuration), not an IPS field; that needs a migration. | - |
| FR-023 | Not applied: owner-only, as for the verdict slice. | - |

Not built here (follow-ups under #726): universe scorecards persisted by a `UniverseScoringJob` (migration),
scan-shortlist membership, `IProposedBookEvaluator` (FR-017), the archetype as an IPS field (FR-022), MCP `get_universe_screen` / `get_scorecard`, the lifekit-common axis strip, and adoption of the library page
template once the pinned `@lifekit-hq/ui` ships it.

## Build status: gap mode (US4)

Built on the universe-screen slice with no migration and no stored state. `GET /api/v1/portfolio-construction/gap`
(`ai.use`, pinned in `RoleFeatureMatrixTests`) and the MCP `get_portfolio_gap` read `GetGapModeQuery`, which runs the
universe screen's own handler for the target (so the coverage set, held and watchlist names, the stored sector data
and the viewer's IPS and risk limits are the same ones the screen shows) and diffs it against `IBookFiguresService`,
the canonical USD book. `GapModeCalculator` is pure and deterministic; there is no model call.

| Requirement | Status in this slice | Where |
|---|---|---|
| FR-019 | Covered: per name and per sleeve, on the USD book figures (never native amounts summed across currencies); sector rows regroup the equities names by the stored sector (`Unclassified` when the source gave none). A theme has no stored per-symbol field, so sector is the only grouping. | `GapModeCalculator` |
| FR-020 | Covered: gap lines are descriptive (status Missing / Underweight / OnTarget / Overweight, points and USD); a held name outside the target is flagged `heldOutsideTarget` and carries its verdict word, which is the call. Every response carries the informational `label`. No order is created. | `GapModeResult` |
| SC-005 | Covered: sleeve current weights use the same arithmetic and rounding as `get_allocation_vs_target` (`Math.Round(value / total * 100, 2)`). | `GapModeTests` |
| US4 scenario 3 | Covered as data: an empty book returns every target name as Missing, percentages only (`hasBook` false), with a note pointing at the universe screen. | `GapModeTests` |

A gap is target minus current, from the two rounded percentages (and the two rounded dollar figures), so a shown row
always subtracts exactly; a column may differ from its total by a rounding residual. A gap within 0.5 point is
OnTarget. A refused policy (IPS targets over 100%) gives no gap.

### Verdict rule table v2

> Superseded: rules version 3 words a share from its Business and Price tag readings and a fund from its top ten holdings (ETF rules version 2). The table below is the version 2 history; the current rules are in `docs/finance-framework.md`, "The verdict word (rules v3)".

Issue #1325 (rules version 2), the owner's call on the table below: the same five words, three changes to v1.
Thresholds are configuration (`Verdict` section, `VerdictOptions`); any change bumps the rules version.
Structure is the regime-adjusted score (raw when there is no regime reading). The **price lens** is the trailing
P/E's distance from its own five-year average, in percent; when that history is missing, the **fallback price lens**
is the forward P/E's distance from the median forward P/E of its peers (Yahoo's similar names, at most 6, only those
with a positive forward P/E, at least 3 of them, and only for a name with a positive forward P/E). The verdict
carries which lens it read (`priceLens`: `own_history` or `peers`); where peer data exists the scorecard's
valuation axis also shows the peer median and the premium as facts beside the own-history figure, and the verdict
reads them only when that history is missing. **Growth** is revenue growth year over year, in
percent. A comparison against a missing axis is never met. Recommend-only: the word never places or sizes a trade.

| # | Rule id | Word | Fires when |
|---|---|---|---|
| 1 | `outside_universe` | NOT SCORED | valuation does not apply (not a single equity) |
| 2 | `no_axis_data` | NOT SCORED | structure, fundamentals, crowding and valuation are all missing |
| 3 | `weak_structure` | AVOID | structure < 30 |
| 4 | `extended_and_rich` | AVOID | crowding is `Extended` and the price lens > 0% |
| 5 | `not_enough_data` | WAIT | structure is missing |
| 6 | `strong_buy` | STRONG BUY | structure ≥ 70, fundamentals ≥ 70, crowding known and not `Extended`, price lens ≤ 10%, **growth ≥ 10%** |
| 7 | `buy` | BUY | structure ≥ 50 and fundamentals ≥ 50 |
| 8 | `buy_fundamentals_missing` | BUY | structure ≥ 50 and fundamentals missing (capped at BUY, FR-008) |
| 9 | `strong_business_weak_trend` | WAIT | fundamentals ≥ 70 and structure < 50 |
| 10 | `trend_without_business` | WAIT | structure ≥ 50 and fundamentals < 50 |
| 11 | `weak_trend_business_unread` | WAIT | structure < 50 and fundamentals missing |
| 12 | `otherwise` | WAIT | no earlier rule matched (structure 30 to 49, fundamentals 50 to 69 or below 50) |

Every WAIT names its reason, in the verdict (`waitReason`, `waitReasonLabel`) and on the dossier beside the word:
rule 5 and 11 read "Not enough data", rule 9 "Strong business, weak trend", rule 10 "Trend without the business",
rule 12 "Short of the BUY bar".

Changes from v1, and nothing else: (a) STRONG BUY also needs growth ≥ 10%, so a clean leader that is not growing, or
whose growth cannot be read, reads BUY; (b) the price lens falls back to the forward P/E against peers where v1 had
no premium to read, in rules 4 and 6; (c) the v1 WAIT rules are split by reason, with no change of word.
`VerdictRulesTests.Calibration_V2DiffersFromV1OnlyWhereAChangeApplies` pins that over a grid of readings against the
v1 table restated in the test. The fundamentals axis carries two data fixes the verdict inherits: gross margin is
derived as revenue less cost of revenue where a filer tags no gross profit (#1327), and a 20-F filer whose provider
quarters cannot resolve EPS growth reads it from fiscal years (`epsYoyBasis` `annual_fallback`).

<details><summary>Verdict rule table v1 (superseded)</summary>

Rules 1 to 4 as above (price lens = the trailing P/E premium only); 5 `structure_missing` WAIT; 6 `strong_buy`
(no growth condition); 7 `buy`; 8 `buy_fundamentals_missing`; 9 `otherwise` WAIT.

</details>

### ETF rule table v2 (look-through)

> Rules version 3 replaced v1's table, which read the fund's own structure and crowding. The fund's own trend now decides nothing.

A non-equity that Yahoo types as an ETF is not `outside_universe`: it is read through its top 10 holdings. Each
holding is scored by the single-name table (rules v3; a holding that is itself a fund, has no symbol and is not cash, or
cannot be scored counts as not BUY and not AVOID), and the fund takes its word from this small table (`Verdict` section:
`EtfBuyWeightSharePctAbove` and `EtfRulesVersion`). A line listed without a symbol is cash when "cash" is a word of
its name (`Cash`, `Cash & Other`, `USD Cash`); any other line without a symbol, such as a private company, counts as
not scored. A holding whose listed symbol is not an equity is looked up once
more before it is scored, through Yahoo's symbol search (cached for a day): a money-market fund (search type
`MONEY_MARKET`) is cash; otherwise the first equity listing under the same bare code (the symbol before its exchange
suffix) whose name shares a distinctive word with the holding's name is scored in its place, so a fund stub such as
`005930.KQ` is scored as the company's equity `005930.KS`. Anything else counts as not scored. The share is the weight
of holdings reading BUY or better, or AVOID, over the listed weight outside cash: cash lines are shown as cash and
count in neither the share nor its denominator. First match fires; there is no STRONG BUY rule, so an ETF word is
capped at BUY. In the published rule table each look-through condition carries a `subject` naming the share it reads
and the weight that share is taken over, such as "Share of the listed weight outside cash reading AVOID", since both
shares sit on the one `LookThrough` axis.

| # | Rule id | Word | Fires when |
|---|---|---|---|
| 1 | `etf_no_data` | NOT SCORED | neither the fund's own timing note nor the look-through could be read |
| 2 | `etf_avoid` | AVOID | more than 50% of the top-10 weight outside cash reads AVOID |
| 3 | `etf_buy` | BUY | more than 50% of the top-10 weight outside cash reads BUY or STRONG BUY |
| 4 | `etf_otherwise` | WAIT | no earlier rule matched |

Holdings come from Yahoo `topHoldings`, then the issuer's holdings CSV mapped per fund in `FundHoldings:IssuerFiles`
(nothing mapped by default), cached for a day. The scorecard carries the basis (`lookThrough`: source, read time,
covered weight, cash weight, the share against its bar, each holding with its word, its `cash` flag and, when it was
scored under another listing, the `listedSymbol` the source gave). When holdings are missing the basis says
so (`unavailable`, or `partial` when some holding could not be scored or fewer than ten were listed): with no holdings read (`unavailable`) the word cannot reach BUY and reads WAIT (NOT SCORED when the fund's own timing note is unread too); a `partial` basis keeps the rules above over the weight it covers. When the source lists fewer than ten holdings, the verdict's look-through reason says so and words the share over the listed weight. A symbol the source cannot type at all keeps `outside_universe`.

## Context

Finance Sentry already judges single names and critiques an existing book:

- The 019 scorecard (`score_candidate`): structure 0–100, fundamentals 0–100, crowding
  `Early | Normal | Extended`, IPS-fit facts and `ScoreEvidence`. It has no composite number (019 FR-007).
- The valuation snapshot (`get_valuation_snapshot`): trailing and forward P/E, EV/EBITDA and dividend yield,
  each against the ticker's own 5-year average, plus consensus target and implied upside.
- The IPS (`get_ips`): goals, horizon, risk, asset-class targets with bands, and exclusions. Allocation drift
  (`get_allocation_vs_target`) measures the book against those targets.
- The 022/039 risk rule set (`check_risk_rules`): position cap, sleeve cap, cash buffer, new-position cap and
  turnover budget.

All of these look **backward** at what the user already holds. A **cold-start user** who holds nothing has
nothing to critique, and no screen ranks a universe at a glance. This feature points the same machinery
**forward**: given an IPS **archetype** (growth, balanced, …) and a scored universe, propose which names to
hold and at what weight. The IPS becomes an input ("here is what to build") as well as a yardstick ("did you
drift?").

The ergonomics come from a competitor's "matrix": a ranked grid of stocks, each with a one-word verdict and a
suggested weight. This spec borrows the at-a-glance read and **rejects the black box**. Every verdict opens
into the facts that produced it.

## Goals

1. **Serve the cold-start user.** A signed-in user with no holdings, no IPS and no risk rule set can pick an
   archetype and get a complete, explained target allocation.
2. **Transparent one-word verdicts.** Each scored name carries one word for scanning (`STRONG BUY / BUY / WAIT / AVOID`), a trade
   call to the owner. The word is a deterministic, documented rendering of the per-axis scorecard. It never
   replaces the scorecard, and every word answers "why?" from the data. The product recommends but never
   places a trade.
3. **Generic, not the operator's book.** Nothing assumes a particular user's holdings. Archetypes are data
   (configuration), not code.
4. **Reuse before build.** The scorers, valuation read, IPS, allocation drift and risk evaluation are reused
   unchanged. The new logic is the verdict mapping, the archetype definitions, the constructor and the gap
   diff.

## Amendment to 019

| 019 clause | Before                                                                                                                            | After                                                                                                                                                                                                                                                                                                                                                                         |
| ---------- | --------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| FR-007     | No composite single-number score. The scorecard presents sub-scores and evidence side by side; weighing them is the reader's job. | Unchanged for **numbers**: no weighted blend, no 0–100 roll-up and no new opaque score is ever stored or shown. **Added:** a categorical **verdict word** may render the scorecard if (a) it comes from a published, versioned rule table over the existing axis facts, (b) every verdict carries the rules that fired, and (c) the per-axis facts stay on screen next to it. |

Everything else in 019 is unchanged, including the append-only `CandidateScore` history, `FormulaVersion`,
the IPS-fit facts and the promote/risk-gate flow.

## User Scenarios & Testing

### User Story 1 — Ranked universe screen (Priority: P1)

A signed-in user opens one screen that lists every name in the scored universe. Each row shows the ticker, the
four axes (structure, fundamentals, crowding, valuation) and the verdict word. The user can sort and filter by
any axis or by verdict. This is the entry point for a user with no positions.

**Why this priority**: The cold-start user has nothing else to look at. The screen is also the only place
where the verdict and the scorecard visual (US2) are seen across many names at once.

**Independent Test**: Seed a scored universe of three names and sign in as a user with no holdings, no IPS and
no rule set. The screen lists all three, with four axes and a verdict on each row, and "not evaluable" shown
where an axis is null.

**Acceptance Scenarios**:

1. **Given** a user with no holdings, **When** they open the screen, **Then** every universe name is listed
   with its four axes and a verdict, and no row depends on the user's book.
2. **Given** a name whose fundamentals cannot be evaluated (for example a foreign private issuer with too few
   periods, see #837), **When** its row renders, **Then** the fundamentals axis reads "no data" with the
   reason, and the verdict follows the rule table's null-axis rule. It is never computed as if the axis were
   neutral.
3. **Given** the user sorts by structure, **When** the list re-orders, **Then** the order uses the raw
   structure score only. No hidden blended rank exists.
4. **Given** a scorecard older than the staleness window, **When** its row renders, **Then** the row shows the
   score's age and a stale marker.

---

### User Story 2 — Verdict drill-down and the scorecard visual (Priority: P1)

Each verdict expands into the full reasoning: the four axis values, the specific facts behind each axis (from
`ScoreEvidence` and the valuation snapshot), and the rule from the verdict table that fired. The same per-axis
strip renders in the universe screen's drill-down and, through #824, in the asset dossier header.

**Why this priority**: The drill-down is a hard requirement of #726. A verdict without it is the black box this
feature exists to avoid.

**Independent Test**: For a seeded scorecard, the drill-down lists every axis fact, names the fired rule with
its thresholds, and states the verdict-rules version. Re-running the mapping on the displayed facts gives the
same word.

**Acceptance Scenarios**:

1. **Given** any verdict, **When** the user expands it, **Then** they see the four axes, the facts behind
   each, and the fired rule. That is enough to answer "why this word?" with no other screen.
2. **Given** the scorecard visual, **When** it renders, **Then** it is a strip of four per-axis chips:
   - structure as 0–100, with any regime-adjusted value beside the raw one, never replacing it;
   - fundamentals as 0–100 or "no data" with the reason;
   - crowding as `Early`, `Normal` or `Extended`;
   - valuation as its raw facts (for example "P/E 31 vs 5y avg 24, target +12%").

   No radar, filled area or other shape implies a single overall score.

3. **Given** a chip, **When** the user expands it, **Then** it shows that axis's evidence (the RS windows,
   extension and volume ratio for structure; revenue YoY, margin level and trend, and EPS YoY for
   fundamentals).
4. **Given** the verdict rules change version, **When** a stored scorecard is shown, **Then** the drill-down
   names the version that produced its word.

---

### User Story 3 — Construct a target allocation for an archetype (Priority: P1)

The user picks an archetype. The constructor returns a proposed target allocation: a set of names with weights,
the cash and non-equity sleeves, and for every name a one-line reason (which archetype gate it passed, its
verdict, why this weight). The allocation satisfies the archetype's constraints and any limits the user's IPS
and risk rule set impose.

**Why this priority**: This is the new capability. It is the reason a cold-start user can start at all.

**Independent Test**: For a fixed seeded universe and the "growth" archetype, the proposal is identical across
runs. Weights sum to 100% including cash, no name exceeds the effective position cap, and every name has a
reason.

**Acceptance Scenarios**:

1. **Given** a cold-start user (no IPS, no rule set) and the "growth" archetype, **When** they construct,
   **Then** the proposal uses the archetype's default constraints and labels each constraint's source as
   "archetype default".
2. **Given** a user whose risk rule set sets `MaxPositionWeightPct` to 8%, **When** they construct, **Then** no
   name exceeds 8%, and the constraint is labelled "your risk rules". The stricter of the rule set and the
   archetype default wins.
3. **Given** an IPS whose `Exclusions` list a ticker or sector, **When** they construct, **Then** no excluded
   name appears, and the screen says it was excluded and why.
4. **Given** too few eligible names to fill the equity sleeve under the position cap, **When** they construct,
   **Then** the remainder goes to cash with an explicit note. The cap is never breached to fill the sleeve.
5. **Given** a proposal, **When** it is produced, **Then** the proposed book has been evaluated by the existing
   risk evaluation, and a proposal that violates a rule is never shown as compliant.
6. **Given** any proposal, **Then** no trade, order or account action is created. Acting on a name goes
   through the existing promote and risk-gate flow (019 FR-011/FR-011b).

---

### User Story 4 — Gap mode for existing holders (Priority: P2)

A user who already holds positions sees the difference between the current book and the archetype's
constructed target: names missing, names overweight or underweight, held names outside the target, and
sleeve-level drift. Each line carries the size of the gap in weight points and as an amount (USD book
figures, displayed in the profile base currency the way the dashboard displays them).

**Why this priority**: It reuses US3's output for the existing user, but the cold-start path (US1–US3) is
complete without it.

**Independent Test**: For a seeded book of two names and a growth target of four, gap mode lists the two
missing names, the over- or under-weight on the held ones, and the cash difference. The current weights match
`get_allocation_vs_target` for the same book.

**Acceptance Scenarios**:

1. **Given** a held name not in the target, **When** gap mode renders, **Then** the name is listed as "held,
   not in target" with its verdict. The gap line only states the position; the verdict word is the call.
2. **Given** a multi-currency book, **When** gap mode computes current weights, **Then** it uses the
   base-currency-converted figures of the existing book read, never native amounts summed across currencies.
3. **Given** a user with no holdings, **When** they open gap mode, **Then** they are routed to US3. Every
   target name would be "missing", so a gap view adds nothing.

---

### Edge Cases

- **Every axis null**: the verdict is `NOT SCORED`, not `AVOID`, and the name is never eligible for
  construction.
- **Fundamentals null on a name otherwise strong**: the rule table decides. The default rule caps the
  verdict one step below the top word, so a missing axis is never read as a passing one.
- **Valuation not applicable** (crypto, a non-ETF fund): the name is outside the v1 universe, which is single
  equities only. An ETF is the exception: it is read through its top 10 holdings (ETF rule table above).
- **Stale score or stale quote**: the stale marker shows. A name staler than the construction window is
  ineligible for construction but still listed on the screen.
- **Scoring failed for one name**: the row shows the failure reason. The rest of the universe and the
  construction still render.
- **Universe empty** (the scan shortlist failed and the coverage universe is empty): the screen shows an
  explicit empty state, and construction refuses with a reason.
- **IPS targets an asset class the universe cannot fill** (bonds, real estate): the sleeve appears at its
  target weight with no names and a note "not built from the universe in v1".
- **IPS sleeve targets do not sum to 100%**: allocation drift (`GetAllocationDriftQuery`) does not normalise
  targets today, so construction needs its own rule (OQ-10: shortfall to cash).
- **Two archetypes give the same names**: allowed, since the weights and reasons still differ by archetype.

## Requirements

### Functional Requirements

**Universe and scoring**

- **FR-001**: The scored universe MUST be shared across users (one scorecard per symbol per scoring run) and
  MUST NOT depend on any user's holdings. Per-user facts (IPS fit, held weight) are computed at read time for
  the viewing user.
- **FR-002**: Universe scorecards MUST be produced by the existing 019 scorers, unchanged:
  `StructureScorer`, `FundamentalsScorer` and `CrowdingClassifier`. They carry the same `ScoreEvidence` and
  `FormulaVersion`. No parallel scoring formula may exist.
- **FR-003**: The universe MUST be bounded and MUST respect the broad-universe-scan rule that structure is
  never computed over the full constituent list (spec `20260910-001634-broad-universe-scan` FR-011). Its
  composition is OQ-1.
- **FR-004**: The valuation axis MUST come from the existing valuation snapshot and MUST be shown as raw facts.
  No 0–100 valuation score may be introduced.

**Verdict**

- **FR-005**: Each scorecard MUST map to exactly one verdict word through a deterministic, versioned rule table
  over the four axes. The same inputs and the same rules version MUST always give the same word.
- **FR-006**: The rule table MUST be published (in the drill-down payload and in this spec's verdict table as
  settled in OQ-3 and OQ-4). Each verdict MUST carry the rules version and the rule that fired.
- **FR-007**: The verdict MUST NOT be stored or exposed as a number. No composite, weighted or rank score may be
  added anywhere (019 FR-007 as amended).
- **FR-008**: A null axis MUST be handled by an explicit rule. It is never treated as a mid value.

**Scorecard visual (C3a)**

- **FR-009**: The scorecard MUST render as a per-axis strip of four chips, each expandable to its evidence. A
  radar, filled polygon or any single-shape summary is out of bounds.
- **FR-010**: The strip MUST be one shared component, used by the universe screen drill-down and offered to
  #824 for the dossier header. Any new primitive it needs MUST land in lifekit-common first.
- **FR-011**: Structure MUST show the raw score. The regime-adjusted value, when present, MUST appear beside the
  raw one and never replace it. The verdict and construction read the adjusted value (OQ-8), and the display
  MUST say which value a fired rule used.

**Archetypes and construction**

- **FR-012**: Archetypes MUST be defined as configuration: an eligibility gate per axis, an ordering, and
  default constraints (position cap, sleeve cap, cash floor, name count). Adding an archetype MUST NOT need a
  code change.
- **FR-013**: The constructor MUST be deterministic and rules-based (OQ-5). Given the same universe snapshot,
  archetype, IPS and rule set, it MUST return the same allocation.
- **FR-014**: The effective constraint for each limit MUST be the stricter of the user's risk rule set and the
  archetype default. The source of every applied limit MUST be labelled in the output.
- **FR-015**: IPS `Exclusions` MUST be honoured. IPS `AllocationTargets` MUST set the sleeve weights when an
  IPS exists; otherwise the archetype's default sleeves apply.
- **FR-016**: Every proposed name MUST carry a reason: the gate it passed, its verdict, and how its weight was
  set (for example "equal weight, capped at 8% by your risk rules").
- **FR-017**: Before it is returned, the proposed book MUST be evaluated by the existing Risk evaluation (the
  same evaluation `check_risk_rules` uses). Any violation MUST be reported on the proposal. A violating
  proposal is never presented as compliant.
- **FR-018**: Construction MUST NOT create trades, orders, candidates, theses or IPS versions. Acting goes
  through the existing promote and risk-gate flow.

**Gap mode**

- **FR-019**: Gap mode MUST diff the current book against the constructed target per name and per sleeve,
  using the existing base-currency book figures. It MUST NOT sum native amounts across currencies (see
  `docs/money-semantics.md`).
- **FR-020**: Gap lines MUST state the size of the gap in descriptive terms ("missing", "overweight by 3.1 pts").
  The trade call is carried by the verdict word (OQ-3), not by an order-style instruction in the gap line. No
  gap line creates or executes an order.

**Surfaces and boundaries**

- **FR-021**: Every read MUST be exposed as an authenticated REST endpoint and as an MCP tool: the universe
  screen, a single scorecard with its verdict, construction and gap mode. Names follow the domain concept,
  never a consumer (constitution VII.3). The MCP tool-count contract test is updated in the same PR.
- **FR-022**: Per-user state (the selected archetype, stored as an IPS field per OQ-7) MUST be owner-scoped with the
  named owner query filter and ship an isolation test. Shared universe scorecards follow the shared-corpus
  pattern (`UserId == null` visible to all).
- **FR-023**: The feature MUST be config-gated (off by default) so it can merge before it is announced.

### Key Entities

- **UniverseMember** _(new)_: a symbol in the scored universe, with its membership source (scan shortlist,
  coverage universe, held, watchlist) and when it joined.
- **UniverseScorecard** _(new, shared corpus, append-only)_: symbol, scored at, structure, fundamentals,
  crowding, `ScoreEvidence`, `FormulaVersion`, plus a reference to the valuation snapshot used. It mirrors
  `CandidateScore` without `CandidateId` or `IpsFit`, both of which are per-user.
- **Verdict** _(new, computed, never stored as a number)_: word, rules version, fired rule id, and the axis facts
  the rule read.
- **Archetype** _(new, configuration)_: key, label, per-axis gates, ordering, and default constraints.
- **ConstructionProposal** _(new, computed)_: archetype, applied constraints (each with its source), sleeves,
  names with weight and reason, cash, risk evaluation result, and the universe snapshot time.
- **GapReport** _(new, computed)_: per-name and per-sleeve lines (missing, overweight, underweight, held not in
  target) with weight points and amount.

## Success Criteria

### Measurable Outcomes

- **SC-001**: A user with no holdings, no IPS and no rule set gets a complete proposal with reasons for every
  name, verified by an end-to-end test against a seeded universe.
- **SC-002**: For every verdict in a seeded fixture, a test re-derives the word from the displayed facts and
  rules version, and the result matches. Coverage is 100% of the rules.
- **SC-003**: No API response, MCP payload or table contains a composite or weighted score field. A contract
  test asserts the response shapes.
- **SC-004**: Construction is deterministic (same inputs give a byte-identical proposal), and no proposed name
  exceeds the effective position cap (property test over randomised universes).
- **SC-005**: Gap-mode current weights equal `get_allocation_vs_target`'s for the same multi-currency book.
- **SC-006**: The scorecard strip has screenshot baselines at 390 px and desktop (the #467 rails) when it ships.

## Decisions (formerly Open Questions)

All ten questions are closed by the owner's answers of 2026-10-07 (the #726 portfolio-construction board). Each row records the owner's 2026-10-07 answer; the build follows it.

| # | Question | Owner's 2026-10-07 answer |
| - | - | - |
| OQ-1 | How is the universe defined? | **(a) plus the existing feeds** (q1 a): the broad-universe-scan stage-1 shortlist (bounded by its cap) ∪ a configured curated list ∪ the viewer's held and watchlist names. The full S&P 500 is reached only through the shortlist pre-filter, so structure is never computed index-wide (scan FR-011). User curation comes later and already partly exists through the watchlist. |
| OQ-2 | Which archetypes ship in v1? | **(b) growth + balanced** (q2 b); dividend is the first follow-up. A dividend archetype needs payout stability, and nothing reads dividend history today (the valuation snapshot has current yield with `HistoryUnavailable`; fundamentals has no dividend concept), so a yield-only screen would steer a cold-start user toward yield traps. Value follows with the 019 v1.1 "what's priced in" section. |
| OQ-3 | What is the verdict vocabulary? | **(a) the competitor's: `STRONG BUY / BUY / WAIT / AVOID`, plus the non-verdict `NOT SCORED`** (q3 a). The owner's words: "I guess we keep verdict words as it tells to trade bro. Because this is the direction we are heading." The verdict is a trade call to the owner, a recommendation and the product's direction, not merely evidence wording. The product still never places trades (019 FR-014 is unchanged: it never executes an order or account action). Letter grades stay out (Out of Scope; fs-825 pick 5 A). |
| OQ-4 | What shape does the verdict rule table take? | **(a) an ordered decision list** (q4 a): first matching rule wins, each rule a conjunction of axis thresholds. (b) points per axis is a composite score under another name and breaks 019 FR-007. Draft rules for calibration, over the **regime-adjusted** structure score (OQ-8): `AVOID` if structure < 30 or (crowding `Extended` and valuation above its own 5y average); `STRONG BUY` if structure ≥ 70, fundamentals ≥ 70, crowding not `Extended`, and valuation not above its 5y average by more than the configured premium; `BUY` if structure ≥ 50 and fundamentals ≥ 50 (or null, capped here per FR-008); otherwise `WAIT`. Thresholds apply to adjusted scores, are configuration with a rules version, and the final table is fixed by a calibration task against stored scorecards before build. **Trend-only note (issue #1529, owner decision 2026-11-23):** an AVOID that the weak-structure rule alone produces (adjusted structure below 30, no other AVOID rule matching) keeps its word, and the scorecard carries a short note that the verdict comes from price structure alone and that fundamentals and valuation did not enter it, so a held name's reader sees why. Rules and thresholds are unchanged. |
| OQ-5 | Is the constructor rules-based or an optimiser? | **(a) rules-based tilts for v1** (q5 a): gate by archetype, order by the archetype's axis keys (lexicographic, never a weighted sum, per OQ-4), take the top N, then equal-weight them, capped and with the remainder to cash. Every weight is explainable in one line. An optimiser needs covariance data and return estimates the platform does not hold, and its output is not explainable per name. |
| OQ-6 | How are weights set inside the equity sleeve? | **(a) equal weight** (q6 a): the simplest rule a user can check by hand. Tiering by verdict would turn the word into a sizing input and comes close to a composite; inverse volatility needs bars, which only shortlist, held and watchlist names have. |
| OQ-7 | Is the selected archetype stored, and where? | **(c) a new field on the IPS** (q7 c). Archetype is policy, so it lives with the IPS and is versioned with it. This **lifts** the earlier scope line that ruled out any IPS schema change: the IPS gains one archetype field (migration, `save_ips` / `get_ips` shape, MCP contract tests), and the owner-scoped IPS storage already covers isolation. Gap mode and the dashboard read the archetype from the IPS. A user with no IPS passes the archetype per request (OQ-9). |
| OQ-8 | What do the verdict and construction read for structure? | **(b) the regime-adjusted score** (q8 b). **Divergence from spec 021**, which keeps the raw score authoritative and treats regime as presentation and ranking context only: here the adjusted structure score feeds the verdict (OQ-4) and the constructor's gates and ordering (OQ-5). The OQ-4 thresholds therefore apply to adjusted scores and are calibrated on them. The raw score stays stored and shown beside the adjusted value (FR-011), and the drill-down names which value fired the rule. 021's rule that the regime never auto-actions (no cash raise, no sell, no promotion block) is unchanged. |
| OQ-9 | Does choosing an archetype write an IPS for a cold-start user? | **(b) no** (q9 b): construction reads archetype defaults. Authoring an IPS stays the deliberate `save_ips` flow, and the proposal shows "archetype default" as the source of each limit, which invites the user to write their own. |
| OQ-10 | What happens when IPS sleeve targets do not sum to 100%? | **(b) put the shortfall in cash** (q10 b): it never invents exposure the IPS did not ask for, and the proposal names the unallocated points as "cash: IPS targets sum to N%". An overshoot (over 100%) refuses with a reason, because the stated policy cannot be built as written. |

## Out of Scope

- Placing trades, orders or account actions, or creating candidates, theses or IPS versions from a proposal.
- An optimiser, backtesting of archetypes, or expected-return figures.
- Any composite or weighted score, letter grade or radar or snowflake visual (fs-825 C3a rejected the radar).
- Non-equity sleeves built from named instruments (bonds, funds, crypto). These are sleeve-level only in v1.
- The dividend and value archetypes in v1 (OQ-2).
- The Finviz-style heatmap (fs-825 C4a: reference only).

## Assumptions

- The October consolidation phase rules out new product surface. This document is the only deliverable now,
  and implementation starts in November.
- The 019 scorers, the valuation snapshot, the IPS, allocation drift and the Risk evaluation behave as they do
  on main at 2026-10-07. [plan.md](./plan.md) lists the exact files that are reused unchanged.
- #837 (FPI fundamentals) keeps reducing null fundamentals, and this feature renders null-with-reason either
  way.
- Archetype default constraints are illustrative until calibrated. They are configuration, and the build
  ships them with a documented source (for example a common retail position-cap convention) and the label "archetype default".
