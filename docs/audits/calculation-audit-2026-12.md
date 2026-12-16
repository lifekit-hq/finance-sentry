# Calculation audit, Home dashboard (2026-12-01, #1568)

A read-only audit. It traces every number the Home dashboard (`/dashboard`) shows to four things:
- its formula (file and function);
- its inputs (table and provider);
- the statement in the finance model it serves;
- a verdict.

The model is the purpose statement (overall wealth and overall spending in one place, plus insights, so the owner never works anything out by hand), the vault's `domains/finance.md` and `projects/finance-sentry/ledger-architecture.md`, and [money-semantics](../money-semantics.md).

Verdicts:
- **ok**: no finding.
- **wrong**: the formula or an input disagrees with the model.
- **redundant**: two paths compute the same number, or nothing reads it.
- **absent**: the model names a number that no code computes.

The money-semantics tests from #1470 (`backend/tests/FinanceSentry.Tests.Unit/MoneySemantics`) are the oracle where they apply.

The audit changed no code and no data. Production was read through `BEGIN READ ONLY` transactions only.

## Trace table

| # | Home number | Formula | Inputs | Model statement | Verdict |
|---|---|---|---|---|---|
| 1 | Net worth (hero) | `DashboardQueryService.GetDashboardDataAsync`: bank + crypto + brokerage + other sources, live; `DashboardController` converts to base currency | `IAggregationService` (bank accounts), crypto and brokerage holdings, manual sources; `CurrencyConverter` | Overall wealth in one place (§8) | ok. Oracle cases 01-07, 13 |
| 2 | Net worth quality badge | `HeadlineFactory` via `NetWorthHeadline` | Source staleness, FX status | Figures carry quality (finance-framework §3.6) | ok |
| 3 | Change amount and % | `dashboard.computed.ts` `changeOf` over `validHistory` (first to last snapshot, total > 0) | `net_worth_snapshots.TotalNetWorth` via `/net-worth/history` (`fromRelativeRange`) | §8: change in net worth, not a return | wrong (span, #1573); redundant (#1577) |
| 4 | Sparkline and stacked area chart | `netWorthAreaSeries`, `carryForward`, `chartedTotals` | `net_worth_snapshots` split columns (`cash_total`, `brokerage_invested`, `crypto_invested`) | §8 chart bands | ok. Oracle cases 17, 19, 23 |
| 5 | "Where it is" allocation bar | `allocation`, `allocationSegments`, `allocationBelowZero` | Snapshot bands on the day shown | §8: share of money held, a band below zero listed | ok |
| 6 | Why it moved: You saved | `GetNetWorthBridgeQuery` savings (`IHonestMonthlyFlowReader.GetWindowNetAsync`) | Bank transactions (honest flow §5) | §8 bridge | ok (window matches #3) |
| 7 | Why it moved: Markets | Bridge `investmentReturn` (sleeve growth, §8) | Brokerage and crypto flows, snapshots | §8 bridge | ok. Oracle cases 24, 26, 27 |
| 8 | Why it moved: change total and "Includes ..." note | `NetWorthBridgeUtils.summary`: End - Start, other = change - savings - return | Bridge `startValue` / `endValue` | §8 | redundant with #3 (#1577) |
| 9 | Spent (tile) | `windowTotals` (`windowFlow` on day ranges, else `monthlyFlow` from `windowStartKey`) | `MoneyFlowStatisticsService` honest outflow (bank transactions, USD fields) | Overall spending in one place (§5, §7) | wrong (span differs from #3, #1573). Oracle case 08 |
| 10 | "X above/below your normal" | `usualWindowSpending`, `windowSpendingVsUsual` | Closed months of the same `monthlyFlow` response | Insights without working anything out by hand | wrong (baseline overlaps the window, #1573); redundant with §15 burn (#1577) |
| 11 | Income (tile) | `windowTotals` inflow | Honest inflow (§5) | Overall spending and income (§7) | wrong (span, #1573) |
| 12 | Saved N% | `savingsRateOf` = (inflow - outflow) / inflow, gated on day ranges | Same as 9 and 11 | §7; §15 pooled rate | wrong (span, #1573); redundant with §15 (#1577) |
| 13 | Book vs SPY, "since <date>" row | `book-performance.computed.ts` `comparison`: longest measured of 1W/1M/3M/1Y | `BookPerformanceService.ComputeBookTwr` over `net_worth_snapshots.BrokerageTotal`, broker flows, SPY bars | Outperform the S&P 500; headline windows rolling 12 months and since inception (ruled 2026-11-15) | wrong (#1574); since inception absent (#1575). Oracle case 25 |
| 14 | Book vs SPY, 3 months row | `shortComparison` | Same as 13 | 3M is context only | wrong (duplicates 13 while 1Y is unmeasured, #1574) |
| 15 | QQQ return | `comparison.qqqReturn` | QQQ bars | Context | ok |
| 16 | Sustained underperformance flag | `sustained`, read as stored | `research.benchmark_relative_records` | §10 alert rule | ok |
| 17 | Top alert | `fns-top-alert`, the open alert with the highest severity | Alerts module rows | Recommend-only, rules not headlines | ok (shows stored alert figures, no calculation of its own) |

### Numbers the model names that Home or the API do not compute

| # | Model number | Where the model names it | Code | Verdict |
|---|---|---|---|---|
| A | Book TWR vs SPY since inception | finance.md benchmark, Q5 | `BookPerformancePeriod` has no inception period | absent (#1575) |
| B | 3-month essential-outflow buffer target and progress | finance.md cash policy, 2026-10-29 | §15 has total burn only; `EmergencyCushionUsd` is null | absent (#1576) |
| C | Drawdown rethink at -40% from peak | finance.md risk preferences | Checked against IPS `MaxDrawdownTolerancePct` (§5b): 40 from IPS v6; it was null at audit time | ok (input ruled and saved, #1578) |
| D | Single position flagged above 30% | finance.md risk preferences | Risk rule set v5 `MaxPositionWeightPct` = 0.30; v4 read 0.25 at audit time | ok (input ruled and saved, #1578) |
| E | IPS sleeve drift against 65/20/15 bands | IPS v5 | Ledger drift alerts from the IPS bands | ok (computed; not a Home number) |

### Computed by the Home API but read by nothing

`GET /api/dashboard/aggregated` computes the following fields, and no frontend file outside models and fixtures reads them:
- `TopCategories`
- `CashUsd`, `InvestedUsd`, `CashHeadline`, `InvestedHeadline`
- `AggregatedBalance`, `AccountsByType`
- per-month `CommittedOutflowUsd`, `DiscretionaryOutflowUsd`, `NetUsd`

The frontend also sums `familySupportOutflowUsd` and `investedOutflowUsd` in `groupMonthly`, and nothing reads either sum.

Verdict: redundant (#1577).

## Worked examples (production, 2026-12-01, the main user)

- **Range 3M, two spans (#1573).**
  - The Change line runs from `net_worth_snapshots` 2026-09-01 (15,311) to 2026-12-01 (14,680): -631, -4.1%.
  - The Spent / Income tiles start on 2026-10-01, when net worth was 19,169. Over the tiles' span the change would be -4,489, -23.4%.
  - Both figures sit under "Last 3 months".
- **"Your normal" on 1M (#1573).** The window is 1 Nov to 1 Dec, and the only closed month loaded is November. The baseline is November's own spending, so the gap is about one day's spending.
- **Book vs SPY (#1574, #1575).** Brokerage snapshots start on 2026-07-01, so 1Y has no close within 7 days of its start and stays null. Both card rows show the 3M pair.
- **Drawdown (#1578).** Net worth is 14,680 against a peak of 20,402 on 2026-09-30, which is -28.0%. The IPS tolerance was null, so nothing would have fired at -40%; IPS v6 sets it to 40 (#1578).

## Doc drift found on the way

These corrections are folded into the issues named:
- money-semantics §7 says the tiles have "no pace comparison", but the code shows "above/below your normal" (#1573).
- §7 says "one range, one story" across hero and tiles, but the spans differ (#1573).
- §10 says the card's first row is since inception, but it is the longest measured period (#1574).
