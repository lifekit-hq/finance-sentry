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

| # | Home number | Formula | Inputs | Model statement | Verdict | Known-answer test |
|---|---|---|---|---|---|---|
| 1 | Net worth (hero) | `DashboardQueryService.GetDashboardDataAsync`: bank + crypto + brokerage + other sources, live; `DashboardController` converts to base currency | `IAggregationService` (bank accounts), crypto and brokerage holdings, manual sources; `CurrencyConverter` | Overall wealth in one place (§8) | ok. Oracle cases 01-07, 13 | Oracle cases 07, 11, 13; `dashboard.computed.known-answer.spec.ts` row 1 |
| 2 | Net worth quality badge | `HeadlineFactory` via `NetWorthHeadline` | Source staleness, FX status | Figures carry quality (finance-framework §3.6) | ok | `dashboard.computed.spec.ts` headline quality |
| 3 | Change amount and % | `dashboard.computed.ts` `changeOf` over `validHistory` (first to last snapshot, total > 0) | `net_worth_snapshots.TotalNetWorth` via `/net-worth/history` (`fromRelativeRange`) | §8: change in net worth, not a return | wrong (span, #1573: fixed); was redundant (#1577): now the one change figure | `dashboard.computed.known-answer.spec.ts` rows 3 and 8 |
| 4 | Sparkline and stacked area chart | `netWorthAreaSeries`, `carryForward`, `chartedTotals` | `net_worth_snapshots` split columns (`cash_total`, `brokerage_invested`, `crypto_invested`) | §8 chart bands | ok. Oracle cases 17, 19, 23 | `dashboard.computed.known-answer.spec.ts` row 4; oracle cases 17, 19, 23 |
| 5 | "Where it is" allocation bar | `allocation`, `allocationSegments`, `allocationBelowZero` | Snapshot bands on the day shown | §8: share of money held, a band below zero listed | ok | `dashboard.computed.known-answer.spec.ts` row 5 |
| 6 | Why it moved: You saved | `GetNetWorthBridgeQuery` savings (`IHonestMonthlyFlowReader.GetWindowNetAsync`) | Bank transactions (honest flow §5) | §8 bridge | ok (window matches #3) | `HomeFlowFiguresKnownAnswerTests` `Bridge_YouSaved_...`; `dashboard.computed.known-answer.spec.ts` rows 6 to 8 |
| 7 | Why it moved: Markets | Bridge `investmentReturn` (sleeve growth, §8) | Brokerage and crypto flows, snapshots | §8 bridge | ok. Oracle cases 24, 26, 27 | `dashboard.computed.known-answer.spec.ts` rows 6 to 8; oracle cases 24, 26, 27 |
| 8 | Why it moved: change total and "Includes ..." note | `NetWorthBridgeUtils.summary`: End - Start, other = change - savings - return | Bridge `startValue` / `endValue` | §8 | was redundant with #3 (#1577): fixed, the total is #3's figure | `dashboard.computed.known-answer.spec.ts` rows 6 to 8 |
| 9 | Spent (tile) | `windowTotals` (`windowFlow` on day ranges, else `monthlyFlow` from `windowStartKey`) | `MoneyFlowStatisticsService` honest outflow (bank transactions, USD fields) | Overall spending in one place (§5, §7) | wrong (span differs from #3, #1573). Oracle case 08 | `HomeFlowFiguresKnownAnswerTests` `Home_Spent_Is474Usd_...`; `dashboard.computed.known-answer.spec.ts` row 9; oracle case 08 |
| 10 | "X above/below your normal" | `usualWindowSpending`, `windowSpendingVsUsual` | Closed months of the same `monthlyFlow` response | Insights without working anything out by hand | wrong (baseline overlaps the window, #1573: fixed); was redundant with §15 burn (#1577): fixed, labelled as a month's pace | `dashboard.computed.known-answer.spec.ts` row 10 |
| 11 | Income (tile) | `windowTotals` inflow | Honest inflow (§5) | Overall spending and income (§7) | wrong (span, #1573) | `HomeFlowFiguresKnownAnswerTests` `Home_Spent_Is474Usd_...`; `dashboard.computed.known-answer.spec.ts` row 11 |
| 12 | Saved N% | `savingsRateOf` = (inflow - outflow) / inflow, gated on day ranges | Same as 9 and 11 | §7; §15 pooled rate | wrong (span, #1573: fixed); was redundant with §15 (#1577): fixed, one definition (§7) | `dashboard.computed.known-answer.spec.ts` row 12 |
| 13 | Book vs SPY, "since <date>" row | `book-performance.computed.ts` `comparison`: longest measured of 1W/1M/3M/1Y | `BookPerformanceService.ComputeBookTwr` over `net_worth_snapshots.BrokerageTotal`, broker flows, SPY bars | Outperform the S&P 500; headline windows rolling 12 months and since inception (ruled 2026-11-15) | wrong (#1574: fixed); since inception was absent (#1575: fixed, served as `BookPerformancePeriod.SinceInception`). Oracle case 25 | `HomeBookVsSpyKnownAnswerTests` `OneYear_...`; oracle case 25; `BookPerformanceServiceTests` `GetAsync_SinceInception_...` for the since-inception window (no Home known-answer test of its own) |
| 14 | Book vs SPY, 3 months row | `shortComparison` | Same as 13 | 3M is context only | wrong (duplicates 13 while 1Y is unmeasured, #1574) | `HomeBookVsSpyKnownAnswerTests` `ThreeMonths_...`; `book-performance.store.spec.ts` |
| 15 | QQQ return | `comparison.qqqReturn` | QQQ bars | Context | ok | `HomeBookVsSpyKnownAnswerTests` `OneYear_...` (QQQ) |
| 16 | Sustained underperformance flag | `sustained`, read as stored | `research.benchmark_relative_records` | §10 alert rule | ok | `book-performance.store.spec.ts` (read as stored) |
| 17 | Top alert | `fns-top-alert`, the open alert with the highest severity | Alerts module rows | Recommend-only, rules not headlines | ok (shows stored alert figures, no calculation of its own) | `top-alert.component.spec.ts` (reads the stored alert; shows the newest unread, not the highest severity) |

### Numbers the model names that Home or the API do not compute

| # | Model number | Where the model names it | Code | Verdict |
|---|---|---|---|---|
| A | Book TWR vs SPY since inception | finance.md benchmark, Q5 | `BookPerformancePeriod.SinceInception`, from the first close that holds value | ok (served since #1575) |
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

Verdict: redundant (#1577). Fixed: the payload carries none of these fields, and no query runs for them.

## Worked examples (production, 2026-12-01, the main user)

- **Range 3M, two spans (#1573).**
  - The Change line runs from `net_worth_snapshots` 2026-09-01 (15,311) to 2026-12-01 (14,680): -631, -4.1%.
  - The Spent / Income tiles start on 2026-10-01, when net worth was 19,169. Over the tiles' span the change would be -4,489, -23.4%.
  - Both figures sit under "Last 3 months".
- **"Your normal" on 1M (#1573).** The window is 1 Nov to 1 Dec, and the only closed month loaded is November. The baseline is November's own spending, so the gap is about one day's spending.
- **Book vs SPY (#1574, #1575).** Brokerage snapshots start on 2026-07-01, so 1Y has no close within 7 days of its start and stays null. Both card rows showed the 3M pair on the audit date; since inception is served since #1575 and opens on the first valued close.
- **Drawdown (#1578).** Net worth is 14,680 against a peak of 20,402 on 2026-09-30, which is -28.0%. The IPS tolerance was null, so nothing would have fired at -40%; IPS v6 sets it to 40 (#1578).

## Known-answer tests (#1626)

Each Home figure has a test that computes it from a fixed set of accounts, transactions, snapshots or bars, with the expected value worked out by hand from [money-semantics](../money-semantics.md), never read back from the code. The test names are in the last column of the trace table.

- Backend, `backend/tests/FinanceSentry.Tests.Unit/MoneySemantics`: `HomeFlowFiguresKnownAnswerTests` (two accounts, UAH and EUR, and eight transactions: Spent 474 USD, Income 2,670 USD, saved 2,196 USD, one internal transfer and one pre-window debit left out) and `HomeBookVsSpyKnownAnswerTests` (book, SPY and QQQ over 1Y and 3M).
- Frontend, `frontend/src/app/modules/bank-sync/store/dashboard/dashboard.computed.known-answer.spec.ts`: the same flows and the audit's own production snapshots (15,311 to 14,680 on 3M) through `dashboardComputed` and the bridge summary.

### Status on main, 2026-12-21

The span (#1573) and book-window (#1574) findings are fixed (#1580, #1582), and their rows now pass. The since-inception gap (#1575) and the one-path finding (#1577) are fixed too. Nothing in the audit is open, so no test asserts a wrong value:

- **Since inception (row 13, row A, #1575): fixed.** `BookPerformancePeriod.SinceInception` (value 4) is served by the API, the weekly brief and `get_book_performance`. It opens on the first close whose cash-inclusive brokerage total is above zero and compares with SPY over the same dates (money-semantics §10). `BookPerformanceServiceTests` pins it: `GetAsync_SinceInception_StartsAtTheFirstValuedClose_AndTakesOutADeposit`, `GetAsync_SinceInception_BridgesAProviderLinkedInsideTheSpan` and `GetAsync_SinceInception_IsLeftOut_WhenNoCloseEverHeldValue`. `HomeBookVsSpyKnownAnswerTests` still covers 1Y and 3M only.
- **One path per figure (rows 3, 8, 10, 12 and the unread fields, #1577): fixed.** The "Why it moved" total is the Change line's own figure, not a second End - Start (`dashboard.computed.known-answer.spec.ts` rows 6 to 8). The savings rate has one definition (money-semantics §7). Typical spending is §15's burn, and Home's line under Spent names the month whose pace it compares with (row 10). The unread fields are gone from the response (`DashboardNetWorthTests` `Payload_CarriesOnlyWhatHomeReads`).
- **Row 17 wording.** The top alert shows the newest unread alert, not the open alert with the highest severity as the trace row first said; it still calculates nothing of its own.

## Doc drift found on the way

These corrections are folded into the issues named:
- money-semantics §7 says the tiles have "no pace comparison", but the code shows "above/below your normal" (#1573).
- §7 says "one range, one story" across hero and tiles, but the spans differ (#1573).
- §10 says the card's first row is since inception, but it is the longest measured period (#1574).
