# Money Semantics — how every number is calculated

Source of truth for Finance Sentry's money math. **Any PR that changes one of these
behaviours must update this document in the same diff.** File references point at the
implementing code; when they disagree, the code is the bug or this doc is stale — fix one.

The rules that apply to *any* number (vocabulary, flow classes, the ten measures, the headline
contract, the valuation rule for a new economy) live in [finance-framework.md](finance-framework.md).
This document records what each existing number means today; a PR that changes money math updates
both, or says in its description why the framework doc is untouched.

Last verified: 2026-12-01 (§10 Book vs SPY rows are the headline windows 1Y and since inception, 3M as context); 2026-11-05 (§16 goal progress, §15 cashflow profile, §14 exchange-rate insight); 2026-10-19 (§11 projections, one engine for the twelve-month figure and FIRE); §10 Book vs SPY relabelled 2026-10-15, holdings-based return added
2026-10-15; headline records (§8, §10) added 2026-10-15; §8 contributions vs growth and the §10 TWR
2026-10-15.

---

## 1. Balance semantics

`BankAccount.CurrentBalance` means different things by account type:

| Account type | CurrentBalance means | Sign |
|---|---|---|
| `checking` / `savings` | Own funds | positive = money you have |
| `credit` | Amount owed | positive = debt |

`BankAccount.CreditLimit` holds the credit line when the provider exposes one, null otherwise.

### Per provider

- **Monobank** (`MonobankHttpClient`, `MonobankAdapter`): the client-info `balance` field
  *includes* the credit limit on credit-enabled cards (`balance = own funds + creditLimit`).
  `MonobankHttpClient.ToStoredBalance` converts: accounts with `creditLimit > 0` store
  `creditLimit − balance` (amount owed) and are typed `credit` regardless of product name
  (a black/platinum card with a credit line is a liability account); accounts without a
  limit store the raw balance. Product-name mapping (`yellow` → credit, etc.) applies only
  when there is no credit line.
- **TrueLayer accounts** (`TrueLayerHttpClient`, `/data/v1/accounts/{id}/balance`): store
  `current` as-is (own funds; can be negative for an overdraft). `available` is fetched but
  not persisted.
- **TrueLayer cards** (`/data/v1/cards/{id}/balance`): `current` is already the amount
  owed — stored as-is with type `credit`; `credit_limit` → `CreditLimit`. Cards are a
  separate endpoint family: they never appear under `/data/v1/accounts`, are discovered at
  connect/reconnect (`FinalizeTrueLayerConnectCommand`) and on every `SyncScheduler` run by
  the account-discovery pass (`AccountDiscoveryService`), and are routed
  by `ProductType == "card"` (`TrueLayerAdapter.CardProductType`).

### Crypto venues (`FinanceSentry.Modules.CryptoSync`)

A `CryptoHolding` is one asset on one venue, unique on `(UserId, Provider, Asset)` — BTC on
Binance and BTC on Revolut X are two rows, and each venue's sync upserts, reconciles and
deletes only its own (`SyncExchangeHoldingsCommandHandler`). `FreeQuantity + LockedQuantity`
is the position; the `UsdValue` readers hand out is already USD — for crypto converted by the
adapter (the last place the quote currency is in scope), for venue fiat at the reader (below) —
so sums over holdings are USD sums (§3). Crypto holdings reach the book as
`AssetClassNormalizer.Crypto` positions (`CryptoWealthSource`), never as banking cash.

- **Binance** (`BinanceHoldingsAggregator`): spot + funding + Simple Earn (flexible = free,
  locked = locked); valued via the `{asset}USDT` pair, or `{asset}BTC × BTCUSDT`; USD
  stablecoins at par; below `Binance:DustThresholdUsd` dropped.
- **Revolut X** (`RevolutXHoldingsAggregator`, `GET /balances`): free = `available`, locked =
  `reserved + staked` (`staked` sits outside `total`). Amounts arrive as strings and are parsed
  as invariant-culture decimals. Valued from `GET /tickers` (`last_price`, else `mid`) via the
  `{asset}/USD` pair, else a USDC/USDT pair at par, else a fiat-quoted pair converted with
  `CurrencyConverter.ToUsd`; a USD stablecoin with no pair is a dollar; an asset no pair can
  price is logged and skipped; below `RevolutX:DustThresholdUsd` dropped.
- **Venue fiat** (Revolut X EUR/USD/… balances — `asset_type = fiat` in
  `GET /configuration/currencies`, or an unconfigured code we hold an FX rate for) is kept as a
  `CryptoHolding` with `IsFiat = true`: its quantity is the native amount, it has no cost basis
  and is never walked for trades. Readers (`CryptoHoldingValuation`) convert it to USD at the
  reader boundary with the current FX rate (§3), like bank balances; a fiat code with no rate is
  valued 1:1 and logged. It counts toward the venue's value and net worth, and in
  `BookFigures` it is **venue cash** — `VenueCashUsd`, part of `CashUsd` — never a crypto
  position and never `BankingCashUsd` (`CryptoHoldingSummary.IsVenueFiat`). The Accounts accordions
  group it in the **Cash** row (with broker cash, below) with no unit price
  (`holdings.computed.ts`).
- **Cost basis — Binance** is reconstructed from the full fill history
  (`CostBasisCalculator`) and resumes from the per-holding `TradeCursor` (next trade id per
  quote pair).
- **Cost basis — Revolut X** starts at connect (`ICryptoExchangeAdapter.TradeHistoryStartsAtConnect`):
  the venue serves fills only in one-week windows, so history before the connect date
  (`ExchangeCredential.CreatedAt`, reset on reconnect) is out of reach. `RevolutXAdapter`
  walks `GET /trades/private/{BASE-QUOTE}` window by window (each ≤ 1 week, asked 1 ms wider
  on both sides and filtered back, so a boundary fill counts once) for every pair whose quote
  is USD, a USD stablecoin (at par) or a fiat currency with an FX rate (converted with the
  current rate — not the rate on the fill date). Fills on crypto-quoted pairs are not priced.
  The cursor (`v1:<ms>`) is the instant every pair was walked to; the walk stops at the moment
  the sync took just before reading balances, and at most 26 windows per call
  (`IsComplete = false` resumes next run). A never-walked holding (`TrackedQuantity` null) is
  paged to that cut-off in one run (`SyncExchangeHoldingsCommandHandler`) — its first ledger
  pass must reconcile the position held at connect — and if the walk stalls short of it, its
  ledger and cursor stay untouched until a later run gets there.
  `ForwardCostBasisLedger` accumulates the fills (weighted average) into
  `TrackedQuantity` / `TrackedCostUsd`, and carries every unit the fills do not explain — the
  position held at connect, deposits, crypto-quoted fills — as `UntrackedQuantity`, taken to
  have arrived before the walk's fills. While `UntrackedQuantity > 0`, `CostBasisUsd` and
  `AverageBuyPriceUsd` are **null** (never guessed) and a sell realizes nothing (its lots'
  cost is unknown); it shrinks tracked and untracked quantities in proportion. A shortfall
  (withdrawal, fee taken in the asset) shrinks all pools pro rata at the end. Closing the
  position to zero clears the unknown lots. `RealizedPnlUsd` is the P&L of sells made while
  every held lot was priced. A failed walk leaves that holding's ledger and cursor untouched
  and fails the sync after the other holdings are walked (`CryptoTradeHistoryException`), so it
  reaches the consecutive-failure gauge (`finance_job_consecutive_failures`, #935) instead of freezing cost basis silently.

### Brokerage holdings (`FinanceSentry.Modules.BrokerageSync`)

A `BrokerageHolding` is one symbol for one user, provider `ibkr` or `inzhur`, unique on
`(UserId, Symbol, Provider)`; `UsdValue` is already USD (converted once at ingest via
`CurrencyConverter.ToUsd`, §3), so sums over holdings are USD sums. Two sources write the same
rows, so every reader sees one set:

- **Live OAuth feed** — a credential that synced successfully within the last 2h always wins.
- **Flex fallback** (`IbkrFlexHoldingsSyncService`, run after each Flex statement sync) — fills in
  only when the live feed is absent or unhealthy. Open Positions → one stock row per symbol
  (per-symbol rows; `LOT` rows only for symbols with no per-symbol row; quantity and value summed,
  average cost quantity-weighted when a symbol repeats across accounts or exchanges). Cash
  Report → one `<CCY> Cash` row per currency (`endingCash`, `CASH` type; the `BASE_SUMMARY` total
  row is skipped so cash is not double counted). Flex rows carry `FlexAsOfDate` (the statement
  `toDate`); statements without a parseable `toDate`, or more than 5 days old (backfill
  windows), are not applied.
- **Reconcile**: after a Flex apply, `ibkr` rows absent from the statement are deleted — stock
  rows only when the statement contains the Open Positions section, `CASH` rows only when it
  contains the Cash Report section. A statement with neither section never changes holdings.
- **Staleness** (`GetBrokerageHoldingsQuery`): live holdings are stale after 1h; Flex-sourced
  holdings are daily by nature, so they are stale only when the newest `FlexAsOfDate` is more than
  4 calendar days before today (UTC), and the response reports `FlexAsOfDate` so the UI states the
  statement date.

#### Inzhur (`InzhurSyncService`, `InzhurHoldingsMapper`)

Inzhur (Ukrainian REIT funds and war bonds) is read once a day from the owner's own cabinet, read-only.
Everything Inzhur reports is in UAH, unless the cabinet itself reports a currency for an asset or the
broker account (then that code wins; a code `CurrencyConverter` has no rate for, or a non-string value,
falls back to UAH). Each row keeps that currency and its amount as reported (`BrokerageHolding.Currency` /
`NativeValue`, never converted) next to `UsdValue`, which is converted once, at ingest (§3).
`GET /brokerage/holdings` returns both as `currency` / `nativeValue` (null `nativeValue` = USD-only row,
e.g. IBKR); an Accounts accordion row shows such a row's price and value in its own currency with the USD figure
muted beneath. The feed-backed rows (P&L, day change) replace the summary's rows only while the profile's base
currency is USD: the feed is USD-only and the accordion header is in the base currency, so any other base keeps
the summary rows (`positionValue` / `balanceInBaseCurrency`) and the rows add up to the header. The wealth summary's brokerage account rows carry the same pair as `nativeCurrency` /
`nativeValue` (the accounts list shows them in that currency with the base equivalent muted) and MCP
`get_account_summary` reports such a row in its own currency. Totals, weights and the donut still sum
`UsdValue` only. Rows stored before `nativeValue` existed read as USD until the next daily sync rewrites
them.

**Units.** The cabinet sends every UAH *amount* in kopecks: the asset details (`totalAmountUAH`,
`investedUAH`), the broker account (`availableBalanceUAH`, `blockedBalanceUAH`, `totalBalanceUAH`) and every
ledger `amount`. Its own web client divides them by 100 for display. *Prices* (`buyUAH`, `sellUAH`, `navUAH`)
are hryvnia. `InzhurHoldingsMapper.FromMinorUnits` is the one place amounts become hryvnia. Rows synced
before this rule (2026-10-12; the bug shipped with the initial sync on 2026-10-07) were 100× too large and are
rewritten by the next daily sync; the net-worth snapshots taken from them, and the rows that carried their
brokerage total forward, are corrected once by a migration (§8, *Inzhur history correction*).

- **Funds and bonds** — one row per asset from `user-assets`, instrument type `REIT` for a fund
  (real estate, so the equity universes built from `STK` never pick it up) and `BOND` for a war
  bond. Quantity is the certificates held; value is the cabinet's own `totalAmount` (kopecks, /100)
  when present, else quantity × sell price (NAV when no sell price), and the two agree to price
  rounding. Average cost is `invested / quantity` (invested /100) when Inzhur reports an invested
  amount, else none. Two lots of one asset merge into one row (quantity and value summed, cost
  quantity-weighted). The symbol is the asset's name, which the `user-assets` row usually lacks, so
  it comes from the cabinet's catalog (`assets/details?assetIds=`). A bond is named by its ISIN first,
  and an asset with neither falls back to `INZHUR-<id>`. The ledger names its rows by the same rule.
- **Cash** — the broker account's available plus order-blocked UAH (kopecks, /100) is one `UAH Cash`
  row (`CASH` type), the way IBKR's cash ledger lands; a zero balance writes no row.
- **Ledger** — every sync pages the whole transaction history (`users/transactions`, newest first,
  cursor `lastExternalCreatedAt`, rows de-duplicated by id). It is stored idempotently on Inzhur's own
  id, in the same tables as IBKR's Flex history, with provider `inzhur` and currency `UAH`. The first
  sync after deploy is therefore the full backfill. Rows that move certificates (Purchase, Purchase for
  bonuses, Sale, Gift Agreement) go to `BrokerageTrades`:
  - units are signed (gift and sale out), and price = amount / units;
  - proceeds follow IBKR's sign (a purchase pays out, a sale brings in, a gift is 0).

  Every other movement goes to `BrokerageCashTransactions` with the cabinet's type and a signed hryvnia
  amount. Deposits, crediting of dividends, distributions and bonuses, and Conversion In are positive.
  Withdrawals, payments out, every tax, the sale commission and Conversion Out or Surcharge are
  negative. A distribution keeps its kind (`DIVIDEND`, `COUPON`, …) in `Code`. A purchase or sale
  without a readable contract keeps its money as a cash row, with its units untracked. A type the
  cabinet adds later is skipped and named in the log, never guessed. Nothing sums these rows today. The
  ledger lets the cost-basis reconciliation (fs-688) verify the cabinet's average cost from the fills,
  converted to USD once at that reader. A holding is explained only by fills of its own provider, so an IBKR
  fill never explains an Inzhur row of the same name. Its net units per asset must equal the snapshot quantity, since
  the snapshot, not the ledger, is the position.
- **Reconcile** — after a successful read, `inzhur` rows Inzhur no longer returns are deleted
  (sold fund, redeemed bond); rows of other providers are never touched. A failed read changes
  nothing: the previous day's rows stay, and go stale. A read whose assets carry a nonzero invested
  or total amount but none of which yields a position (a moved quantity field) is refused the same
  way; assets with no amounts (a sold-out account) reconcile to empty.
- **Staleness** — each provider is judged on its own cadence; Inzhur's rows are stale 36 h after
  their last sync (`BrokerageFreshness.Daily`), so one missed daily run is not yet stale.
- **Net worth** — the rows are ordinary brokerage holdings, so they enter the brokerage total
  (§8) with no Inzhur-specific path.

**Holdings slices.** `GET /brokerage/holdings` tags each position with `assetClass`, the
`AssetClassNormalizer` bucket of its `InstrumentType`. The Accounts accordions' position groups and
weights slice **Cash, Bonds, Real estate, Equities, Crypto**: broker `CASH` rows (IBKR
`<CCY> Cash`, Inzhur `UAH Cash`) and venue fiat share the Cash slice; Inzhur `BOND` and `REIT`
rows are Bonds and Real estate; other classes (commodities, unclassified) stay with Equities;
non-fiat crypto is Crypto. A row's weight is its share of the whole page total, cash included,
so Cash is a slice and cash never inflates the Equities rows. Cash rows are not holdings with a
dossier: they link nowhere, and the command palette omits them.

**Position share of book** (`DossierPositionSection.ShareOfBookPercent`, asset dossier hero): the
position's USD value over the book's `TotalValueUsd`, cash included - the same denominator as a
Holdings row's weight - rounded to two decimals; null when the book total is not positive.
`PositionCapPercent` beside it is the IPS single-position cap (`MaxPositionWeight` x 100), the bar the
size-vs-cap meter and the "within the cap" check compare the share with.

**Recommendation sizing** (`RecommendationSizing`, `RecommendationPositionReader`, the Ledger's Decisions
queue and the dossier card, #1069). A proposal is sized against the same canonical book: the position's
USD value (summed across venues) over `TotalValueUsd`, cash included, so "12.2% to 9.5% of book" uses the
same denominator as the share of book above. The unit price is the live quote in the listing's major
currency (minor units such as GBp are normalized), converted with `CurrencyConverter.ToUsd`; without a
quote it falls back to the holding's own USD value per unit. Exit sells the whole position; Trim sells
the requested USD or, without one, the excess over the single-position cap, rounded **up** to whole
shares so the trim reaches the cap; Add buys the requested USD after the risk gate (clamped to its
`MaxCompliantSizeUsd`), rounded **down** so it never exceeds the request; crypto sizes to six decimals.
`sizeUsd` is the position's USD value for an Exit and shares x the USD unit price (2 dp) otherwise;
before/after shares of book are rounded to two decimals. The order text's limit is the quote in its own
currency. These are proposals: Finance Sentry never places the order, and the book only moves when the
owner's own fill is ingested.

**Return decomposition** (`DossierPositionSection.Returns`, `PositionReturnCalculator`, asset dossier
hero). Where a holding's return came from, in USD, read from the fills and dividend rows ingested for
the symbol (`IPositionLedgerSource`: IBKR Flex trades and cash transactions, Inzhur cabinet rows;
crypto fills are not ingested):

- **Average-cost walk.** Fills are replayed oldest first. A buy adds `quantity x price` plus the
  commission paid to the open cost, converted at the historical FX rate of its trade date
  (`IHistoricalExchangeRateService`). A sell releases its share of the open cost (matched units over
  units held) and realizes `quantity x price x rate on the day - commission - released cost`. A disposal
  with no price (an Inzhur gift) releases cost without realizing a gain.
- **Unrealized** = the holding's USD value now minus the open cost re-priced at today's FX rate.
  **Currency** = that open cost at today's rate minus the same cost at the rates of the buys - what the
  trade currency's move against the dollar added. A USD holding's currency component is 0.
  **Dividends** = dividend and distribution credits net of the tax withheld from them, each at its
  pay-date rate. **Total** sums the non-null components.
- **Coverage.** `complete` when the fills explain the whole holding (units after the walk equal the
  quantity held, and no sell exceeds what was bought). `partial` when they do not (history before the
  first ingested fill): only the holding's own cost-basis gain (value minus the provider's
  `CostBasisUsd`) and the dividends stand, realized and currency are null; dividends are null too when
  no income row was ingested. `unavailable` when nothing was ingested: unrealized is the cost-basis
  gain, the rest null. Never filled with zero.
- **Average cost** (`AverageCostNative`, `CostCurrency`): open native cost over units, set only for
  complete coverage in a single trade currency. The chart's avg-cost line uses it when that currency
  is the chart's quote currency; otherwise, on a USD-quoted chart only, `CostBasisUsd / quantity`;
  otherwise no line.

**Asset chart and performance strip** (`GET /research/assets/{symbol}/chart`, `AssetDossierResult.Performance`).
Closes are the Yahoo chart series in the asset's own quote currency (crypto as `{SYM}-USD`), never converted
across currencies; a minor-unit quote (`GBp`/`GBX`, `ZAc`, `ILA`) is divided by 100 and labelled `GBP`/`ZAR`/`ILS`
(`MinorUnitCurrency`), as are the valuation price and analyst targets, so price, band and the user's target
share one unit.
The S&P 500 line is SPY's close on (or carried forward to) each of the asset's dates, rebased so it starts at
the asset's close on the benchmark's first date: it compares the two paths, not prices. It covers the window
only when that first benchmark close is within 5 calendar days of the asset's first close (a weekend or
holiday start); otherwise its change % is null and the page draws no line (an asset older than SPY, as on the
Max tab). Change % is first to last close of the
window; the 52-week high and low are closing values, not intraday extremes; "from 52w high" is the last
close over that high minus 1. Trade markers are the ingested fills inside the window, each at its own
trade price and currency.

**Interactive price chart** (`GET /research/assets/{symbol}/bars`, `YahooPriceBarService`, `PriceBarPlan`). OHLCV
bars from the same Yahoo chart source, in the asset's own quote currency, never converted, with the same
minor-unit normalisation as above (`MinorUnitCurrency`: prices divided by 100, currency relabelled). Unlike the
strip's closing-based figures, the response's `WeekRange` is the **highest high and lowest low** (intraday
extremes) of the 52 weeks ending at the last daily bar; when the series is younger than a year it is the range
since `From` (`CoversYear` false). Bars come with up to 200 extra bars before the window so a moving average is
defined from the window's first bar; `Truncated` means the asset's history starts after the period does.

**Notable moves** (`AssetDossierResult.NotableMoves`, `NotableMoveLinker`, `NotableMoveOptions`, config section
`NotableMoves`, #1218). A day is a notable move when its close-to-close return against the previous close in the
same Yahoo series (own quote currency, no conversion; skipped when the previous close is not above 0) is, rounded
to 0.1 %, at least `ThresholdPct` (default 5) in absolute value, up or down. Only days within the last
`VisibleDays` (30) are listed, newest first. Each move is joined to the News articles and Radar signals already
ingested for the symbol whose UTC date is within `WindowDays` (default 1) of the move's UTC date, ranked by whole
days from the move, then relevance (news: symbol in the title +2, sole tagged ticker +1; signal: `ALERTED` 3,
`NOTABLE` 2, else 1), then the newer item, at most `MaxLinksPerMove` (5). Items are read by date range, not from
the dossier's newest-first capped lists. No match is an empty link list (the page says no linked news or signal
was found); nothing is inferred as a cause. The block is null when there is no price history.

**User target** (`PUT`/`DELETE /research/assets/{symbol}/target`, `AssetPriceTarget`). A per-person fair-value
price for one symbol, stored as entered (above 0, at most 1e9) with the major currency of the price it was
set against (optional ISO code). It is the user's own number, drawn beside the analyst mean and low/high (Yahoo `financialData`,
source named); the app computes no fair value of its own.

**Cash rows elsewhere.** The same cash definition (`AssetClassNormalizer.Cash` on a broker
`InstrumentType`, `IsVenueFiat` on a venue balance) tags cash on three more surfaces; none of them
changes a number:

- **Accounts list** (`GET /wealth/summary`): a broker `CASH` row has `accountType = "cash"` (venue
  fiat already did) instead of `"brokerage"`, and the page shows a **Cash** label on it and does
  not link it to a dossier. The type is read only by `AccountBalanceMath` (credit accounts), so the
  institution, category and net-worth totals and the category % are exactly as before: cash stays
  in its sleeve, because that page is where the money is held.
- **MCP `get_account_summary`**: each entry carries `isCash`, true for non-credit bank accounts,
  broker cash and venue fiat, false for invested positions and for credit accounts (a debt is not
  cash). The `isCash` entries sum to cash held; `BookFigures.CashUsd` also nets the owed credit
  balances. A credit account is still listed with its provider balance (the amount owed, §2), as
  before.
- **MCP `get_tax_lots`**: cash rows are not lots and are left out. They have no cost basis or gain
  to report.

### Failure behaviour

A failed balance fetch **keeps the prior stored balance** — never zeroes it. Both the
Monobank path (rate-limit) and the TrueLayer path (`ScheduledSyncService`) follow this;
zeroing recorded phantom net-worth drops.

### Closed and vanished accounts

An account leaves every **live** balance in two steps (`BankAccount.CountsInLiveTotals`, one rule for every reader):

1. **Vanished** - the provider's successful account-list read has not named it for 24 h or more
   (`AbsentSince`, written only while a sibling of the same connection is still listed). Its balance is excluded from
   live net worth, Accounts totals, aggregation and the cash-shortfall projection even though it is not retired yet; the list naming it
   again clears the mark and restores the balance. This stops a reissued card's balance counting twice (the balance of
   a reissued card migrates to its successor).
2. **Retired** - `ClosedAt` is set (Dormant 7 days with `ResourceGone` **and** absent from the list, or an exact-IBAN
   reissue). From `ClosedAt` the balance is excluded for good; reopening (one tap, or reappearing in the list) restores
   it.

What does not change:

- **History keeps its currency.** A closed account stays `IsActive = true` (that flag is the person's removal), so its
  transactions still convert at the account's own currency (a UAH card's history converts as UAH). Readers that
  label history use `GetNonLiveAccountSummariesAsync`; they never sum its balance.
- **Past snapshots are unchanged.** Net-worth snapshots written before `ClosedAt` keep the balance they recorded; only
  snapshots from `ClosedAt` on omit it.
- **Transactions are kept** in the ledger and in flow windows.
- `GET /accounts` still returns the account (with `closedAt`, `closedReason`, `predecessorAccountId`, `absentSince`,
  `previousLast4` / `panChangedAt` for an in-place card reissue, and the read-only `productType` / `cardValidTo`) and
  its `currencyTotals` skip it. The Accounts page lists a retired
  account in a collapsed "Closed accounts (n)" section, never in a live group, and shows its balance as the last known
  figure at closure, not a live one. Reopen is offered on every closed row except one retired as `Reissued` (its
  successor carries the balance, so reopening would count the same money twice); Remove is offered on all.

## 2. Liability sign convention

`FinanceSentry.Core.Utils.AccountBalanceMath` is the single authority:

- `IsLiability(accountType)` — true only for `"credit"`.
- `SignedForNetTotal(accountType, amount)` — negates credit balances.

**Aggregates** (net worth, currency totals, banking sleeve, wealth institution/card-group
totals, liquidity projections) always sum `SignedForNetTotal(...)`. **Per-account display**
keeps the raw positive value ("you owe X"), matching how banks present credit cards.

**Presentation** (frontend, display only): every negative on Accounts reads with a minus sign in the
error tone. A credit account with a positive stored balance shows `-€120.00` (`AccountBalancePipe`
negates the amount and its muted equivalent, `~ -$130`; zero or negative — an overpaid card — shows
as stored), and an institution, card-group or category total that nets negative reads `-$917.82`
(`MoneyUtils.format`). The sign convention above is unchanged — only the display negates.
Net worth totals stay signed.

### Display visibility

**Hidden is display-only; totals unchanged.** A person's asset-visibility preferences (`HideEmptyBalances`,
`HideSmallBalances`, `SmallBalanceThreshold`, read through `IUserAssetVisibilityReader`) decide which rows a list
tucks away. They never touch a figure: net worth, sleeve, institution and card totals, snapshots, the cash-shortfall projection, MCP
and AI all sum every row, hidden or not.

`AssetVisibility.Classify(valueInBase, isOwed, prefs)` (Core) labels a row `empty`, `small` or none:

- **empty** — value exactly 0, when `HideEmptyBalances` is on. Uniform for every provider; a paid-off credit
  card (owing 0) is empty.
- **small** — a positive value below the threshold, when `HideSmallBalances` is on. The threshold is one amount in the
  person's base currency for every asset type; the service sums in USD, so it converts the threshold once with
  `CurrencyConverter.ToUsd` and compares USD with USD.
- **never small:** a card or loan with anything owed, any negative value (an overdraft or borrowed position), and a row whose value is unknown (an unpriced position).
  Institutions are never hidden, only their rows.

`/wealth/summary` annotates instead of dropping: `AccountBalanceDto.HiddenReason`, `CardGroupDto.HiddenReason`
(every sub-account hidden) and the institution's `HiddenCount` / `HiddenTotal` (signed, in the response currency,
already inside the institution total). Monobank cards and pockets are all returned, flagged.

**Presentation** (frontend, display only): Accounts keeps flagged rows out of an institution's main list and
gathers them under one collapsed `N hidden · $X` row at the end of the institution (`HiddenCount` and signed
`HiddenTotal`, formatted by `MoneyUtils.format` in the base currency), closed by default and remembered per device.
The three preferences are edited in Settings → Preferences, saved with the profile; the threshold must be above 0 and
at most 100 in the base currency (`SMALL_BALANCE_THRESHOLD_MAX` mirrors the server bound). Accounts applies
them.

`/crypto/holdings` and `/brokerage/holdings` (the Accounts accordions) annotate each position with `HiddenReason` the
same way, through the same `Classify` (`AssetVisibility.ClassifyPosition` wraps it). Their DTOs are in USD, so the
base-currency threshold is converted once to USD at the handler (`AssetVisibility.ResolveInUsdAsync`, shared with
`/wealth/summary`). A position with a quantity but no price is unpriced (value unknown) and a short or negative one
is never `small`, so neither is hidden. `TotalUsdValue`, the page total and every portfolio weight sum **all**
positions: an Accounts accordion closes its hidden positions behind a collapsed "N hidden · $X" row and splits by the
API's `hiddenReason` without deciding anything itself. Group totals and weights still include the hidden rows.

## 3. Currency conversion

- Convert **once, at the reader/query boundary**, via `CurrencyConverter.ToUsd(amount,
  currency)` — never sum native amounts across accounts (UAH + EUR is not USD).
- **Net-worth snapshot guards** (`NetWorthSnapshotService`, `FrozenQuoteDetector`): a sleeve that cannot be trusted
  this run is carried forward from the previous row and flagged stale. (1) A carried **zero** is never carried again:
  when the previous row is itself a stale zero for a sleeve that has recorded value on an earlier day, no row is
  written for the day (it stays unavailable in the history) until the sleeve reads again; a sleeve that never held
  value (a broker never connected) keeps carrying its zero. (2) A brokerage sleeve whose **liquid** quote is priced
  the same per share as at its latest capture on an earlier weekday (Risk `holding_snapshots`, compared on weekdays
  only) keeps its measured figure but is flagged stale. Cash, REIT and bond rows and the Inzhur platform are never
  judged, and neither is a symbol that was already flat on a quarter or more of its earlier weekday moves (thin ETFs);
  a holding with fewer than eight earlier moves counts as liquid. The day after a market holiday can read as frozen.
- Every DTO crossing an aggregation boundary carries a `…Usd` field; aggregations sum only
  that field.
- **Presentation currency (#851).** Aggregation stays USD. The dashboard (`GET dashboard/aggregated`),
  net-worth history, wealth-summary and projection (`GET wealth/fire`, `GET wealth/projection`, `GET wealth/income-lens`) controllers re-express those USD figures in the profile
  `baseCurrency` once, at the response boundary (`CurrencyConverter.FromUsd`), and return the code
  (`baseCurrency` / `currency`; projection amounts carry no `…Usd` name and are plain base-currency amounts). USD, an unset profile, or a currency with no rate (e.g. BTC)
  resolves to USD (`CurrencyConverter.ResolveBase`). The `…Usd` field names are historical: on
  those responses they hold base-currency amounts. MCP tools and the Telegram FIRE brief read the
  handlers directly and stay USD.
- Rate table: process-wide, refreshed daily at midnight UTC by the FX job
  (`Program.cs`), seeded with hardcoded fallbacks until the first refresh.
- **Unknown currency falls back 1:1, and says so.** `CurrencyConverter.Convert(amount, currency)`
  returns a `ConvertResult(Amount, FxStatus)`; `ToUsd` is its amount-only adapter. Status, best to
  worst: `EXACT` (a rate from the last live refresh, or USD), `NEAREST_PUBLISHED` (historical: the
  closest earlier published day), `TODAY_RATE` (historical: no feed published, today's rate used),
  `SEED_TABLE` (the hard-coded seed, not a live rate) and `UNKNOWN_1TO1` (no rate; the amount passed
  through unchanged — never thrown on). A figure carries the **worst** status of what it summed
  (`BookFigures.FxStatus`, `NetWorthSnapshotData.FxStatus`), mapped to the reason codes `FX_TODAY_RATE`
  (today's-rate and seed-table) and `FX_UNKNOWN_1TO1`. Net-worth history reports `FxReasons` per
  point: the snapshot row stores the worst status of what the job summed (`net_worth_snapshots.fx_status`,
  nullable, additive; zero-quantity holdings are left out; a sleeve carried forward from the previous row
  folds that row's status in), a backfilled row stores the worst of its accounts' statuses with
  `TODAY_RATE` as the floor (it is valued at today's rate), a row with none recorded falls back to
  `IsApproximate` reading `FX_TODAY_RATE`. Each per-source row (R8) carries its own FX reasons, returned per source in
  history's `sources`; the row-level `FxReasons` still reads `fx_status`. A
  brokerage or crypto row's USD value is converted at sync time, so its status is re-derived from the
  rate table in force at read. `CurrencyConverter.IsKnown` remains for callers outside these paths.
- **Net-worth history in a non-USD base converts each row at its own date's rate (C4).** One batched,
  cached lookup of the base currency's published rates covers the window
  (`IHistoricalExchangeRateService.GetPublishedSeriesAsync`; the stored USD rows are not rewritten). A row
  on a date the feed published uses that rate (no reason); a weekend or holiday uses the closest earlier
  published rate within 7 days (`NEAREST_PUBLISHED`, reason `FX_NEAREST_PUBLISHED`); nothing published inside
  that bound falls back to today's rate (`TODAY_RATE`, reason `FX_TODAY_RATE`); a row dated today is shown at
  today's live rate. The row carries the worst of this and its stored reason. The window's change headline
  (`VALUE_CHANGE`) is the last visible converted row minus the first, its percent taken over the first row's
  base amount (still withheld across a scope change or from a non-positive start), and its FX reason is the
  worse of the two end rows' - so with a flat USD net worth and a moving rate the base change is non-zero and
  equals what the rows show. USD base and MCP stay USD.
- **Dated EUR boundary (reporting, e.g. tax schedules).** `IEurReportingConverter.ToEurAsync(
  amount, currency, onDate)` values an amount in EUR at the rate for the *transaction date*, never
  today's rate. EUR in is EUR out unchanged. It routes through
  `IHistoricalExchangeRateService.GetPublishedRateAsync`, which returns only a rate a feed
  actually published for that date (or the closest earlier published day within 7 days, for
  weekends/holidays). **No published rate → `EurConversion.RateMissing = true` with a null
  amount** — it does not fall back to the live table (unlike `GetDailySeriesAsync`, which does)
  and never returns zero; callers must surface the gap. Cross rate = USD-per-unit(currency) ÷
  USD-per-unit(EUR) on that date. It is additive: the USD aggregation path above is unchanged.
- **A rate may never be compared to another rate without a freshness check.** The seed table
  is live until the first refresh and survives any feed outage after it (the refresh job
  keeps the current table when the feed yields nothing), so `IsKnown` says nothing about
  whether a rate is current. Normalising magnitudes tolerates that — the total is approximate
  either way. Judging a bank's implied rate *against* the table does not: the measurement is
  the gap between them, so a drifted reference invents one. Gate such reads on
  `CurrencyConverter.AreRatesFresh(maxAge)` (`RatesUpdatedAtUtc` is null until the first
  refresh, and an ignored empty feed never moves it) and stand down rather than publish a
  figure. `FxSpreadDetectionJob` is the one such consumer today.
- **Two amounts judged at a tolerance finer than the table's drift are partitioned, not
  converted.** Converting is the right move when the result is a *total* — a few percent of
  rate error degrades it and nothing else breaks. It is the wrong move when the converted
  number is then compared against a threshold tighter than the error itself. `ToUsd`'s error is
  not bounded by the seed's drift: `FallbackRates` seeds four currencies (USD/EUR/GBP/UAH) and
  `ToUsd` returns anything else *unchanged*, so a PLN charge converts 1:1 and lands ~4× from its
  dollar value — enough to fabricate a step, a plan switch or a third cluster out of nothing. Even
  among the seeded four, a drift of a few percent against a 15% tolerance leaves no margin. The
  freshness gate that `FxSpreadDetectionJob` uses is the obvious alternative and was declined
  here: standing detection down on a stale table makes it intermittently blind to real hikes,
  where partitioning costs only the charges from before the move. Subscription price detection
  therefore prices a
  merchant off the charges in the currency it bills *today*
  (`SubscriptionDetectionAlgorithm.InCurrentBillingCurrency`) — a merchant's charges are grouped by
  name alone, and a user's accounts span currencies, so without that partition moving a
  subscription from a GBP card to a EUR one reads as a clean 18–27% "price hike" (inside every
  repricing guard) that no merchant charged. The price-change event (1217,
  `SubscriptionPriceChange.TryCreate`) applies the same rule at the point it compares two
  consecutive charges: charges in different currencies are never compared, so a card moved
  between accounts records no change.
- **An amount and its currency are restated together.** Any entity holding both must assign
  both on every update path — `DetectedSubscription.UpdateFromDetection` takes `currency`
  alongside the amounts for this reason. A row left labelled with the old currency while its
  numbers changed unit is not a cosmetic mislabel: the spend summaries run
  `ToUsd(amount, row.Currency)` over it, so the whole rate becomes the error.

## 4. Transaction lifecycle (pending / posted / dedup)

- Dedup hash: `HMAC-SHA256(accountId|amount|date|description)`
  (`TransactionDeduplicationService`). Pending rows hash on `TransactionDate`; posted rows
  on `PostedDate`.
- **`PostedDate` is not a settled-at stamp.** No adapter writes the time a row actually
  cleared: `MonobankAdapter` sets it to the transaction date even for a hold,
  `TrueLayerAdapter` writes null while pending and the row's own timestamp once posted. It is
  therefore either equal to `TransactionDate` or null, never later. Reads that want "when did
  this settle" cannot get it from here — `PostedDate ?? TransactionDate` (which §5 buckets on)
  is a null-guard, not a different date.
- **Settle-in-place**: if a posted candidate hashes identically to a stored *pending* row
  (Monobank holds keep their date when they clear), the stored row is flipped to posted
  (`ScheduledSyncService.PersistAndReconcileAsync`). The same step covers a pending row the
  reconciler already retired: its hash still sits on the unique index, so a settled candidate
  that hashes to it **reactivates and settles that row** instead of being dropped as a duplicate
  (#1229).
- **PendingReconciler**: a pending row whose posted twin exists under a *different* hash
  (date moved — the TrueLayer case) is retired (soft-deleted, `IsActive = false`). The twin is
  matched on account + amount + description, **dated on or after the pending row and at most
  `PendingReconciler.SettlementWindowDays` (7) later, and claimed one-to-one**: oldest pending
  row first takes the earliest free posted row in its window, and a posted row that already
  retired a pending row (the account's retired rows are loaded for this) cannot retire another
  across syncs. Without the window, last month's posted rent retired this month's pending rent
  (#1229). A row that settled in place in the same run never retires another pending row. The
  description goes through
  `SettlementDescriptionNormalizer` first, because a provider may also **rewrite the text** on
  settlement: AIB splices a `TxnDate: 02Sep2026` stamp into the booked copy that the pending
  copy never carried. Comparing raw text missed the twin, so neither row was retired and the
  payment counted twice in every figure derived from it. Normalization is deliberately narrow —
  only that stamp — since merging two genuinely distinct transactions is the worse failure.
  The **amount** is compared as-is, so **a hold that settles at a different amount is never
  retired** — it stays active alongside its posted row. That is routine for a cross-currency
  charge, where the settled amount is the bank's, not the hold's.
- **Repair of rows retired before the date-aware rule (#1229)**: `repair-retired-pending
  [--dry-run]` (`scripts/repair-retired-pending.sh`; `RetiredPendingRepairService`) reactivates
  rows the old reconciler retired (no archive reason, retired on or after 2026-07-23 11:20 UTC,
  active account) that have neither an active same-day twin (account, type, amount, day) nor a
  posted row the current reconciler rule would pair with them, and settles those the provider now
  reports as booked. Idempotent; run once by the owner, after the fix is deployed.
- **Sync lookback overlap**: settled transactions keep their original timestamp, so a pure
  watermark fetch would never re-observe them once the watermark passes — every
  incremental sync therefore re-reads a trailing 7-day window (`ResyncLookbackDays` in
  both adapters). Dedup makes the overlap idempotent; it is what feeds settle-in-place
  and the reconciler.
- Net effect: a real purchase *usually* exists as exactly one active row; it may be
  `IsPending` for a few days, then becomes posted either in place or via retire-and-replace.
  A hold that takes longer than the lookback window to settle stays pending until a manual
  resync (reset the account's `LastTransactionSyncAt`).
- **The exception a reader must count on**: where the settled amount differs from the hold's,
  neither settle-in-place (hashes differ) nor `PendingReconciler` (amounts differ) fires, and
  the two rows coexist indefinitely. A reader that sums both double-counts the purchase; a
  reader that divides one leg by another measures a rate nobody was charged. **A reader that
  judges a figure per row therefore filters `!IsPending`** — `DuplicateChargeDetectionJob`,
  `CategorySpikeDetectionJob`, `SubscriptionDetectionJob`, `FxSpreadDetectionJob` and
  `BackfillNetWorthHistoryCommandHandler` (§8) all do.
  Monthly flow (§5) deliberately counts pending money and so does *not* filter it, and
  therefore double-counts such a purchase. (Not the FX conversion above: both its legs carry
  transfer categories and §5 excludes them either way.) Not yet addressed — what flow should
  do with a hold whose posted twin it can already see is a policy decision, not a
  reader-local filter.

## 5. Monthly inflow / outflow ("Spending (MTD)", "Monthly Outflow")

`MoneyFlowStatisticsService.GetMonthlyFlowAsync`:

- **Fetch window**: month-aligned — `MonthWindow.StartOfMonthsAgo(months)`, i.e. UTC
  midnight on the first of the month N back. `months` comes from the dashboard's selected
  range (`DashboardRangeUtils.months`: 1W/MTD/1M=1, 3M=3, 1Y=12, All=120; YTD = the closed
  months since January, at least 1). So "3M" loads **three complete calendar months plus the
  one in progress** — the backend always returns N closed months and the current one, which
  covers each range's window (§7: the tiles total `windowFlow`, below, or for YTD and ALL the
  month buckets cut back client-side by month key) — and no bucket is ever a fragment of a
  month. (It used to be a raw
  `UtcNow.AddMonths(-n)`, which started mid-month and left the oldest bucket holding a
  handful of days — it charted as a collapsed bar and yielded a savings rate computed
  from a single day.)
- **Day-level windows (1W, MTD, 1M, 3M, 1Y)**: the presets follow IBKR's set (1W, MTD, 1M, 3M,
  YTD, 1Y, ALL). The day-level ones start on a day, often mid-month, so `GET /dashboard/aggregated` takes an
  optional `windowFrom` (a `yyyy-MM-dd` UTC day, clamped to `[history start, today]`) beside
  `windowMonths`; with it the response also carries `windowFlow` — the same monthly buckets
  with only the movements on/after that day (`GetWindowFlowAsync`) — which the tiles total, and
  the top categories and counterparty movements are cut at the same day. `monthlyFlow` stays
  whole-month so the charts never plot a fragment. Every window is anchored on **UTC calendar
  days**, like the rest of the dashboard: 1W = today and the 6 days before it, MTD = the 1st of
  the UTC month, **1M, 3M and 1Y = rolling** (the same day one, three or twelve months back,
  clamped to that month's last day — so 1M differs from MTD), YTD = 1 January UTC (month-level,
  via `windowMonths`). The
  Savings drill-down (`GET /dashboard/flow-breakdown?from=&to=`) takes the same days
  (inclusive; `to` defaults to today) instead of a month. The Transactions ledger's summary
  line (`GET /dashboard/spending-summary?accountId=&from=&to=`, all optional, open ends reach
  the first day ever / today) reads the same Spending bucket of that breakdown, so its
  base-currency outflow and top category exclude transfers and investment routing like the
  tiles, for any account or date range.
- **Bucketing**: calendar UTC month on `PostedDate ?? TransactionDate`. The trailing
  bucket is month-to-date and is returned deliberately: it feeds the dashboard's
  range-total tiles. Callers must keep it out of month-over-month comparisons
  (see §7).
- **Included**: active transactions, **pending included** — a card hold is committed
  spending (excluding it made the month's outflow a fraction of reality).
- **Excluded**: internal transfers, two ways — (a) pair-matched via
  `TransferDetectionService` (cross-currency aware; pending rows participate, since
  pending money counts in the flow), (b) category-based `TRANSFER_IN` / `TRANSFER_OUT`.
  Note: credit-card repayments are transfers (moving money onto your own card), so they
  are rightly excluded — the *spending* is counted on the card itself when the provider
  exposes it (Revolut's TrueLayer integration does not: its card is invisible, so only
  the repayments are observable at all).
- **Loan and installment repayments are NOT transfers.** Monobank books them under the
  wire-transfer MCC 4829, the same MCC a genuine card-to-card transfer carries, so the MCC
  map alone buried the mortgage and every розстрочка repayment in `TRANSFER_OUT` and dropped
  them out of outflow (≈15% understated; issue #553). `LoanRepaymentClassifier` runs ahead of
  the MCC map on every path that categorizes a transaction and books them
  `LOAN_PAYMENTS` — real spending, and a repayment of principal is money that has left. It
  claims a debit on two signals: an installment wording
  (`InstallmentPlanRecognizer.IsInstallmentTransaction`), or a commitment key that belongs to
  an ACTIVE `installment`-kind `DetectedSubscription` **whose expected amount the debit is
  within 15% of** — the only way to reach a mortgage, whose description is a bare masked card
  number. The amount test is load-bearing, not a nicety: `MerchantNameNormalizer` strips the
  trailing group, so `400000******0002` keys as `400000` and every card issued on that BIN
  shares the key; without it a ₴200 transfer to a friend's card would book as a mortgage
  payment. Credits are never claimed, and a `subscription`-kind commitment (Netflix, a
  recurring transfer to a person) is never claimed, so genuine transfers on MCC 4829 stay
  excluded. A brand-new plan's first repayment is not yet detected, so it reads as a transfer
  until the next detection pass plus a re-categorization.
- **One ladder decides every category.** `ITransactionCategorizer` is the single ordered rule
  chain, and Monobank ingest, TrueLayer ingest and the `recategorize` backfill all run it and
  nothing else — a backfill can therefore only confirm or correct an ingest decision, never
  reverse one. The order, highest first: the runtime-editable `merchant_keywords` bridge (an
  admin keeps the last word on a wording); the loan/installment rule above; the AIB ATM cash lodgement rule (a `credit` whose description starts `*ATMLDG` is `INCOME`, the owner's call in #1239; debits and withdrawals never match); the provider's own
  category (a bank calling "To Go Sushi" *Restaurants* beats the directional prefix below);
  the directional-transfer / savings-jar description (which outranks the MCC map because
  Monobank tags jar operations with the charity MCC 8398); then the MCC map (the
  `mcc_categories` table; a code with no row falls back to `MccRangeClassifier`, the rules that
  seed it), which is direction-blind, so a `credit` it resolves to `TRANSFER_OUT` is re-keyed
  `TRANSFER_IN` (Monobank books incoming «Від: …» transfers under MCC 4829 as credits). A rung resolving
  to `UNCATEGORIZED` has not claimed the row, so the ladder continues past it; when no rung
  claims it the result is null, which keeps a backfilled row eligible for a provider re-fetch.
  The statement wording these rules match (the AIB `*ATMLDG` lodgement marker, the directional
  transfer prefixes, the installment markers and prefixes, the words that name no merchant such as
  Ukrainian «переказ») is rows of the `bank_sync.detection_phrases` table (kind, phrase, provider,
  locale, optional MCC / category condition), seeded from `DetectionPhraseSeedData` and read through
  `IDetectionPhraseProvider`; a wording is added or changed by editing a row, and an edit takes
  effect on the next API restart, like `merchant_keywords`.
  Before the ladder was shared, the three paths disagreed: the backfill re-buried savings jars
  as charity spend and re-claimed admin keyword overrides on any MCC-bearing row, and TrueLayer
  ingest never consulted the loan rule at all.
  Sharing the ladder is only half the contract — **every path must also feed a rung the same
  shape**. The provider rung takes a canonical key, never a bank's raw wording: ingest maps the
  live classification, and the backfill maps the stored `SourceCategory` back through the same
  `TrueLayerCategoryMapper` (`ToSourceCategory` / `MapStored` are inverses kept side by side).
  Hand that rung a raw string and canonical-key validation rejects it, the rung is skipped on
  that path alone, and the directional-prefix rung below re-labels a restaurant `TRANSFER_OUT` —
  out of outflow entirely, and unrecoverable, since the re-fetch pass skips rows that already
  carry a `SourceCategory`.
- Outflow = sum of `debit` amounts, inflow = sum of `credit` amounts, per currency, plus
  USD-converted fields. Transactions on deactivated accounts resolve to currency
  `"UNKNOWN"` (converted 1:1).
- **Not cached** — recomputed per `/dashboard/aggregated` request. The dashboard polls
  every 5 minutes; the transaction-ledger stat card fetches once at page load.

### 5.1 Counterparty flows (family clearing house, investment routing)

`CounterpartyClassificationService` runs **once per request** and its result is handed to
both the money-flow and the top-categories reader, so a movement can never be spending in
one and a transfer in the other.

- A transaction belongs to a counterparty when a seeded rule matches its description or
  merchant name (case-insensitive substring). First counterparty whose rule matches wins.
- **Counterparties are per user.** `CounterpartyRepository.GetForUserAsync` reads the user's own
  rows plus system defaults (`UserId = Guid.Empty`, applied to everyone). Only the generic
  investment-routing default (M012) is a system default; the family, household and own-name
  counterparties (M011, M014, M016, M019) are one person's data, so migration M030 re-keys them
  to the single Owner account (nothing changes when there is not exactly one Owner; the original
  rows are kept in `bank_sync.counterparties_rekey_backup`). A new person-specific counterparty
  is a row for that user, never a system default.
- Matched transactions leave the normal pass entirely: they are excluded before
  transfer pair-matching, so they cannot be double-excluded or double-counted.
- **Classification is per DIRECTION, gross — there is no netting between the two
  directions of the same counterparty.** Every credit from a counterparty is inbound and
  every debit to it is outbound, in full, even in the same month. Netting the pair was the
  original bug in a new costume: a month with ₴18k of rent in and ₴13k of support out
  reported ₴5k of income and *no spending at all*.
- The counterparty's **flow role** decides where each direction lands:

  | Role | Outbound | Inbound |
  |---|---|---|
  | `family_support` | `OutflowUsd` + the `FAMILY_SUPPORT` category (real spending) | `InflowUsd` (rent is income) |
  | `investment` | `InvestedOutflowUsd` only — never outflow or spend | neither: capital coming back is not earnings |
  | `household` | `OutflowUsd` (a bill paid as a transfer, e.g. the mortgage) — but **not** `FamilySupportOutflowUsd` and not the `FAMILY_SUPPORT` category | `InflowUsd` (a refund of a bill is money back) |
  | `self_routing` | nothing — the user's own money mid-hop (e.g. Revolut → mom → Monobank, whose legs share no statement words so pair detection can't see them) | nothing |

  Rules can carry an optional account-currency filter, and a currency-scoped match beats a
  generic one — «Від: Оксана Лисенко» in UAH is rent (`family_support` income), in EUR it is
  the same wording on a routing hop (`self_routing`, excluded).

  `self_routing` also covers the user's **own** EUR accounts (`Own accounts (EUR)`, M019): an
  AIB → Revolut hop reads `*MOBI ALEX MORGAN IE…` on one statement and `Payment from Alex
  Morgan` on the other. The legs share nothing pair detection can key on and settle on
  different days, so the credit read as INCOME and inflated gross income and the savings rate
  every month it happened. Counterparty classification is per direction, so one rule retires
  both legs; the direction-blind `alex morgan ie` → `TRANSFER_IN` keyword that used to patch
  the inbound leg (and mislabelled the outbound one) is dropped in the same migration.

  Known gap: `household` outbound joins outflow but no spending *category* — top-categories
  only emits a synthetic row for `family_support` — and it always lands as discretionary,
  never committed (#560 owns commitment matching for manual obligations).

- Output is ordered by (month, counterparty name) so re-running over a fixed window
  reproduces the same buckets in the same order.
- Each month's counterparty flows are emitted as **one synthetic USD row per month**
  (native amounts zero — the classification is already currency-normalised), never
  folded into a per-currency bucket's USD figures.
- **Native per-currency subtotals** (`CounterpartyMonthlyFlow.ByCurrency`, one
  `CounterpartyCurrencyFlow(Currency, Received, Sent)` per account currency the counterparty
  moved money in that month): a presentational breakdown alongside `InflowUsd`/`OutflowUsd`,
  never a second source of truth. `InflowUsd`/`OutflowUsd` remain the sum, across
  `ByCurrency`, of each entry's native `Received`/`Sent` converted once via
  `CurrencyConverter.ToUsd` — the same per-transaction conversion the USD totals were already
  built from, just no longer discarded after summing. A statement or digest that wants to show
  a reader "you owe them ₴X, not some converted figure" reads `ByCurrency`; every aggregation
  (money-flow statistics, top categories, savings rate) reads only the USD fields and never
  sums a native amount across currencies, per the cross-account rule in §0/backend rules.

**The family clearing statement** (`GetFamilyClearingStatementQuery`,
`Application/Queries/GetFamilyClearingStatementQuery.cs`) projects one month of
`CounterpartyMonthlyFlow` into a `FamilyClearingStatement` for direct reading — "who sent/received
what this month" — without re-deriving anything: it calls
`ICounterpartyClassificationService.ClassifyForWindowAsync` and nothing else, so it can never
disagree with the money-flow reader above.

- **Lines are `family_support` counterparties only.** `household` is a bill, not a person;
  `investment` is not a family flow; `self_routing` is the user's own money mid-hop. Each line
  carries gross `ReceivedUsd`/`SentUsd` (never netted, same rule as above) and a `ByCurrency`
  list of native `(Currency, Received, Sent, Net)` subtotals mirroring `CounterpartyMonthlyFlow.ByCurrency`
  — `Net` here is presentational too.
- **`NetUsd` on a line and `SupportTotalUsd`/`ReceivedTotalUsd` on the statement are
  presentational only.** They are derived from the already-gross `ReceivedUsd`/`SentUsd` figures
  for display and never feed back into `MonthlyFlow` or any aggregation.
- **Reconciliation invariant:** because `SupportTotalUsd` is the sum of `SentUsd` over the
  statement's (`family_support`-only) lines, and both are computed from the same
  `CounterpartyMonthlyFlow` rows for the same month and window, `SupportTotalUsd` always equals
  `MonthlyFlow.FamilySupportOutflowUsd` for that month — the two cannot drift because they share
  one input.
- **`ExcludedRoutingLegs`** counts the `self_routing` counterparty-month buckets left out of the
  statement for that month, so a reader sees money was deliberately excluded rather than missing.
  It does not count `investment` buckets — those are excluded from the statement's own accounting
  entirely, since C2 scoped the statement to family, not every non-`self_routing` role.
- **Rent fields** (Ship 3 of issue #434): `Counterparty` carries a nullable
  `ExpectedMonthlyInflowAmount`/`ExpectedMonthlyInflowCurrency` pair, set or cleared together via
  the `PUT /api/v1/counterparties/{id}/expected-inflow` endpoint (ownership-scoped; rejects a
  non-ISO-4217 currency or a non-positive amount). A line's `RentExpectedAmount`/
  `RentExpectedCurrency`/`RentConfirmed`/`RentShortfall` are populated only when the counterparty
  is `family_support` **and** has an expectation configured; otherwise all four are null.
  `RentConfirmed` compares the month's **native** gross received in the expected currency (read
  from `ByCurrency`, not `ReceivedUsd`) against the expected amount — **deliberately no FX
  conversion**: an inflow in a different currency never counts toward confirmation, since "rent
  arrived" is a same-currency fact, not a cross-currency total. `RentShortfall` is the positive
  gap (`expected − native received`) when not confirmed, and null once confirmed.

### 5a. Committed vs discretionary outflow

`OutflowUsd` is partitioned into `CommittedOutflowUsd` + `DiscretionaryOutflowUsd`; the two
always sum back to it, and no figure is committed unless it is already in `Outflow` (so
transfers are in none of the three).

**`CommittedOutflowRules` (`BankSync/Application/Services/CommittedOutflowPolicy.cs`) is the
only place the definition lives.** Consumers load it once per user via `ICommittedOutflowPolicy`
and ask it; none of them re-derives a rule. An outflow is **committed** when ANY rule fires:

- **(a) an active detected commitment** — the key derived by
  `CommitmentKeyResolver.Resolve(MerchantName, Description, Amount, Mcc)` is the key of one of
  the user's `DetectedSubscription` rows whose status is `active`, read through
  `IActiveSubscriptionsReader.GetActiveCommitmentMerchantKeysAsync`. Both kinds count, and each
  is keyed the way the detector keys it: recurring services by
  `MerchantNameNormalizer.NormalizeDetectionKey`, installment (розстрочка) plans by
  `InstallmentPlanRecognizer.PlanKey` (`installment:{merchant}:{roundedAmount}`). The resolver
  mirrors `SubscriptionDetectionJob`'s own routing between the two detectors — that is what
  keeps the stored key and the matched key from drifting apart. A plan's identity includes its
  rounded monthly amount, so concurrent plans at one shop stay distinct and only the plan the
  user actually holds is claimed.
  A manual row (`IsManual`) is added from a picked transaction
  (`DetectedSubscription.CreateFromTransaction`, `POST /subscriptions`) and stored under that
  transaction's `CommitmentKeyResolver` key, so rule (a) matches its debits directly. Detection
  never re-keys or overwrites a manual row (`SubscriptionDetectionResultService.ShouldUpdate`);
  instead `SubscriptionDetectionJob` hands every charge to
  `TrackManualCommitmentsAsync`, which advances the row's last and next charge dates from
  charges under its key (`DetectedSubscription.RecordCharge`), so a commitment with too few
  charges for detection still follows its transactions, and the stale sweep lapses it like a
  detected row when they stop. An older hand-typed row is stored under
  `manual:{kind}:{merchant}`, a form no transaction ever derives, and is neither tracked nor
  swept (`DetectedSubscription.IsTracked`) until the user links it to a transaction
  (`POST /subscriptions/{id}/link`, `LinkCommitmentCommand`), which re-keys it to that
  transaction's key and turns tracking on; nothing re-keys it automatically and no migration
  does. A pick anchors the row on the latest same-key charge, not the picked one
  (`ICommitmentTransactionReader`; `GET /subscriptions/candidates/{transactionId}` exposes that
  anchor so the Add dialog pre-fills its amount from the latest charge, the user may edit it, and
  the amount they confirm is what is stored): that charge's date, amount and account currency become the
  last charge, so the row is current at once instead of waiting for the daily job, and
  `OccurrenceCount` is the number of same-key charges on distinct dates up to it, so an
  installment starts with the payments already made. Cadence is not forced to monthly: the
  reader infers it from the median gap between distinct same-key charge dates (a median over
  200 days is annual, otherwise monthly; none with fewer than two charges) and the anchor lookup
  returns it so the Add dialog pre-selects it, monthly when there is no history. The server
  always stores the cadence the user submits (`cadence`, monthly or annual, anything else is a
  400 `INVALID_COMMITMENT_CADENCE`, absent means monthly) for a new, restored or linked row. An installment is stored under `installment:{merchant}:{roundedAmount}` built from the picked charge's amount (`InstallmentCommitmentKey`, reusing `InstallmentPlanRecognizer.PlanKey`; a key that is already installment-shaped is kept), so its anchor, charge count and cadence cover only charges of that amount and unrelated purchases at the same merchant (an Apple Store installment among other Apple purchases) neither start it part-way through its term nor advance it; subscriptions keep the merchant-shaped key. The reader exposes both reads (`FindAsync`, `FindInstallmentAsync`), `GET /subscriptions/candidates/{transactionId}` takes a `kind` query parameter to choose between them, and `SubscriptionDetectionJob` offers each charge to `TrackManualCommitmentsAsync` under both its resolved key and its installment-shaped key, without changing `CommitmentKeyResolver`. `CommittedOutflowPolicy` is unchanged, so an installment added at a merchant the recognizer does not know does not claim that merchant's debits as committed outflow. An installment's `StartDate`
  stays null on add and restore so `GetFxImpactQuery` (§14) estimates the baseline from the
  last charge and occurrence count; a link keeps the legacy row's typed start. Adding or linking onto a key held by a dismissed,
  completed or potentially cancelled row, or a detected row of the other kind, restores that
  row from the pick (`DetectedSubscription.TrackFromTransaction`); only an active row of the
  same kind answers 409, naming that row. Rule (a) still claims a legacy row's debits:
  `CommittedOutflowPolicy.LoadForUserAsync` separately reads active legacy rows' display names
  via `IActiveSubscriptionsReader.GetActiveManualCommitmentMerchantNamesAsync` and folds
  `MerchantNameNormalizer.NormalizeDetectionKey(name, null)` for each into the same key set rule
  (a) matches against; the stored key is untouched, only the match set is widened (#560). A
  row keyed by a transaction is left out of that read, since its own key already matches.
- **(b) a committed category** — `RENT_AND_UTILITIES` or `LOAN_PAYMENTS`. Rent is the largest
  fixed outflow in the book and the detector can never see it: the same payee for the same
  amount every month is not a merchant recurrence signature. A loan payment is a debt
  obligation whether or not a plan was detected behind it. The set is deliberately just these
  two; `GENERAL_SERVICES` and `TRANSPORTATION` mix subscriptions with impulse spend.
- **(c) a counterparty obligation** — the flow role assigned by the counterparty classification
  (§5.1, spec 044) is `family_support` or `household`. Applied per ROLE, not per debit, because
  counterparty transactions are filtered out of the per-debit pass and re-enter as one
  synthetic USD row per month. `investment` and `self_routing` are absent because they are not
  spending at all; a counterparty saved with no role is spending that names no obligation and
  falls to discretionary.
- **(d) a user pin** — the debit's `MerchantNameNormalizer.NormalizeDetectionKey` is one of the
  merchant keys the user pinned (`committed_merchant_pins`, unique per `(UserId, MerchantKey)`).
  This is the escape hatch for the obligations only the user knows about: a standing payment to
  a person, a gym with a lock-in, a service billed too irregularly for the detector to promote
  it. Keyed on the **detection key**, not on `CommitmentKeyResolver.Resolve`, because a pin
  names a MERCHANT and must claim that merchant's charges even when an individual row is shaped
  like an installment repayment (which the resolver keys `installment:{merchant}:{amount}`, a
  form no merchant pin can equal). A debit whose merchant cannot be named collapses to the
  `unknown` key and is never claimed by a pin — otherwise one pin would take the whole unnamed
  tail of the book; the write path (`CommittedMerchantKey.Derive`) refuses to mint that key and
  the rule refuses to honour it. Managed via `GET`/`POST`/`DELETE /api/v1/committed-merchants`
  and the `committed_merchants` MCP tool. Pinning is idempotent: two spellings of one merchant
  normalize to one key, and two concurrent pins of it both report the row that exists.
  Unpinning accepts either the merchant text or the listed `merchantKey` — both derive to the
  same key, because `NormalizeDetectionKey` is a fixed point over its own output.
  **A pin is an exact key match, not a substring search**: a row that carries no
  `MerchantName` keys off its whole description, so a pin on `Telemart` does not claim
  `Щомісячний платіж telemart - monomarket`. Looser matching would let a pin on a common word
  swallow unrelated spend; the cost is that pins are ineffective on description-only rows.

**Discretionary** = every other non-transfer outflow. Derived as
`OutflowUsd − CommittedOutflowUsd` (and, on the synthetic row, `expense − committed`) so the
partition is exact; converting the two subsets independently would let rounding pull them off
the total.

- **Currency**: the committed native sum is per (month, currency) bucket and is converted
  with `CurrencyConverter.ToUsd` at the same reader boundary as `OutflowUsd`. Commitments
  are billed in UAH, EUR and USD, so only the `…Usd` fields may be added across rows.
- **Status is point-in-time**: cancelling a subscription today reclassifies its past charges
  as discretionary. The split describes today's commitments, not history.
- **Known under-count**: a full early payoff ("Повне погашення") is not keyed as a plan — the
  detector uses payoffs only to mark a plan completed, and a completed plan is no longer
  `active` — so a payoff reads as discretionary unless its category carries it. Ordinary spend
  — groceries, restaurants, clothes — is discretionary by construction, which is the point.
- **Known under-count, narrow**: a legacy hand-typed commitment (see rule (a) above; a row added from a transaction matches by its stored key) still cannot match a
  debit whose statement carries no `MerchantName` and names the merchant only inside its free-text
  `Description` in a form `MerchantNameNormalizer.Normalize` cannot recover verbatim from the
  merchant's display name — the same shape of gap rule (d) documents for pins. This is now the
  only case a legacy row cannot match; every other debit for a manually pinned merchant is
  committed (#560).
- **Known over-claim**: rule (b) inherits whatever the ingest ladder (#553) put in its two
  keys, and `RENT_AND_UTILITIES` is wider than rent — the telecom MCC range 4812–4900 and the
  `top-up` keyword land there, so an ad-hoc mobile top-up reads as committed alongside the
  monthly phone plan. Accepted rather than carved out: a statement line carries nothing that
  tells a plan payment from a discretionary top-up, and narrowing by MCC inside the policy
  would put a second categorization opinion next to the ladder that owns it. The amounts are
  small; rent, utilities and loans are not.
- **Coverage**: measured at 7.9% of outflow under rule (a) alone (comment on issue #538,
  2026-09-03), and ~18% once #553 restored the mortgage and the monomarket repayments to
  outflow — both below the 40% bar #538 set for charting the split, which is why the figures
  are on the API and not on the dashboard. Rules (b) and (c) are the widening; the share has
  NOT been re-measured on production since, and #554 is not done until it has been. See
  `specs/045-committed-vs-discretionary/`, `specs/553-loan-repayment-categorization/` and
  `specs/554-committed-outflow-policy/`.

## 6. Top spending categories

`MerchantCategoryStatisticsService`: same filters as monthly flow (active, pending
included, transfers excluded, debits only, USD-converted) over the same month-aligned
window (`MonthWindow.StartOfMonthsAgo`), but **flat — not month-bucketed**. Displayed as
"Top Spending Categories (3M)" etc., following the dashboard's selected range. The dashboard
endpoint takes an optional `windowMonths` (calendar months, in-progress one included, clamped
to `1..months+1`) that moves the window start to the first of that month, so the donut covers
exactly the range the tiles total (§7) while the charts still get their `months` of closed
history (the day-level presets also pass `windowFrom`, which cuts the donut at that day — §5). Family-support outflow is narrowed to the same start month.

Unlike the bar charts (§7) this **includes the in-progress month**. A composition is not a
period-over-period comparison, so a partial month does not distort it the way it distorts
a bar sitting next to complete ones — and dropping the freshest spending from "where does
my money go" would be a real loss.

**Every row drills into its own transactions.** The ledger's category filter
(`GetAllTransactionsQuery`, `category=` on `GET /accounts/transactions`) uses the same keys
the statistics group by, including the two that no stored column holds as such:

- `UNCATEGORIZED` matches a null `MerchantCategory` as well as the stored key, because the
  statistics group a null category under it.
- `FAMILY_SUPPORT` is never stored on a row. The query runs the same counterparty
  classification (§5) over the window and matches the debits a `family_support`
  counterparty claimed, whatever their stored category (usually `TRANSFER_OUT`).

With the row's `type=debit` and window (§7), the ledger lists the debits the row totals. It
can list a few more: the statistics also set aside own-account transfer pairs and debits
claimed by a `self_routing`, `investment` or `household` counterparty, and the ledger's
category filter still matches those on their stored category.

## 7. Month-bucketed charts vs. range-total tiles

Frontend (`dashboard.computed.ts`; the day-level `windowFlow` it totals comes from the backend, §5). The in-progress month is kept out of the bar
charts and included in the range-total tiles, and the split is deliberate.

**Charts plot complete calendar months only** — the *Income vs Spending* chart reads the
`completeMonths` window. A partial month as a bar next to complete ones is an
apples-to-oranges comparison: income reads as collapsing, and a savings rate would swing to
absurd magnitudes (the since-removed savings-rate chart read -500,000%), because salary posts
once — often on the last day — so until then the month holds a full run of spending against
stray small credits.

**The Income / Spending / Savings card totals the selected range, in-progress month
included** — one range, one story across the hero, tiles, charts and top categories. The
heading names the window (`HISTORY_RANGE_TILE_HEADINGS`: "Last 7 days", "Month to date",
"Past month", "Last 3 months", "Year to date", … "All time").

**Which days a range covers (the one rule).** Every Home figure for a range — the net worth
Change line, the chart, "Why it moved", Spent, Income and Saved % — covers the same days, in
UTC, through today:

| Range | First day |
|---|---|
| 1W | today and the 6 days before it |
| MTD | the 1st of the current month |
| 1M / 3M / 1Y | the same day 1 / 3 / 12 months back, held to that month's last day (31 May → 28 Feb for 3M) |
| YTD | 1 January |
| ALL | no start (the net worth series opens at its first snapshot; the tiles total every loaded month) |

`DateRangeUtils.dayWindowStart` computes the first day; the net worth history, the bridge
(`fromRelativeRange`) and the tiles (`DashboardRangeUtils.windowFrom` / `windowDates`) all read
it. On 1 December 2026, 3M is 1 September through 1 December for every figure. (Until #1573
the tiles of 3M and 1Y started on the 1st of the month `windowMonths - 1` back, one month
later than the Change line under the same heading.) For the day-level ranges the tiles sum the
response's `windowFlow` (§5), the movements from that exact day; for YTD and ALL they sum the
`monthlyFlow` buckets from `windowStartKey` on.

- *Income* / *Spending*: the summed USD inflow / outflow over the window.
- *Spending against your normal* ("€X above/below your normal" under Spent): the window's
  spending against what the same number of days cost at the usual pace. The usual pace is the
  spending per day of the **closed months that end before the window starts**, among the
  months the response loaded; a month the window reaches into is never part of it, or the
  window would be compared with itself. When no such month is loaded the label is withheld,
  not computed. With the history the dashboard loads (§5 `months`), only MTD and a 1W inside
  the current month have one (the previous month); a 1W reaching into the previous month, 1M,
  3M, 1Y, YTD and ALL load no closed month before their window and show no label.
- *Savings*: `(inflow − outflow) / inflow` over the window, `—` when the window has no
  inflow. On the ranges of a month or less (1W / MTD / 1M) only, it is also withheld until
  inflow reaches `INCOME_LANDED_FRACTION` (50%) of outflow: salary posts once, often on the
  last day, so early in the month the raw rate is technically correct and completely
  misleading. Longer windows hold whole months of income and need no gate.

**Drill-downs carry the window.** Clicking the Income / Spending tile or a top-category row
opens Transactions with `type` / `category` (a top-category row sends `type=debit` too, since
it totals debits only) plus `from` / `to` (`DashboardRangeUtils.windowDates`):
inclusive `YYYY-MM-DD` bounds — the range's first day from the table above — through today
for the day-level ranges and the last day of the current month for YTD, so the list covers
what the tile totals. The ledger's 3M period chip is the same window, so a 3M drill-down
lands on it.
`All` is unbounded and sends no bounds. The Savings tile and the "Breakdown →" link open
the breakdown page on the same window (`DashboardRangeUtils.breakdownParams`: `from` / `to`
through today, plus the `months` of history the dashboard loaded so transfer pairs resolve the
same way; `All` sends only `to`). The ledger shows the active bounds as a removable
"Dates" chip and ignores malformed values. The charts drill the same way: a Top spendings
donut slice behaves as its category row (the folded "Other categories" slice opens nothing),
and an Income-vs-Spending bar opens that one calendar month's credits or debits
(`DashboardRangeUtils.monthDates`, not the selected window, since the bars are closed months).

This is the same split Binance and IBKR use: the current period feeds the tiles; the bars
are closed periods.

## 8. Net worth

- **Headline stat** ("Net Worth" card): computed **live** per request —
  banking (signed per §2, USD per §3) + crypto holdings + brokerage holdings
  (`DashboardQueryService`).
- **Cash / invested sub-line** ("invested X · cash Y" under the headline): `cashUsd` and
  `investedUsd` on the dashboard payload are `IBookFiguresService`'s `CashUsd` and
  `InvestedValueUsd` (bank + broker + venue cash vs everything else), converted to the
  profile base currency at the controller like the headline. Credit-card debt nets against
  cash (§2: cash is what you would have after paying the cards, so it can be negative), and
  USDT/USDC are crypto positions, not cash. The split is presentation only: the headline
  total stays the live sum above and is not derived from the two figures. When a book source
  was stale (`BookFigures.IsStale`) both are null and the sub-line is hidden rather than
  showing a partial split; it is also hidden while the chart is being scrubbed, as the split
  is live only.
- **Headline records** (finance-framework §3.6): the dashboard payload carries the total, cash and invested
  figures a second time as typed records (`netWorthHeadline`, `cashHeadline`, `investedHeadline`), computed
  in USD and converted to the base currency at the controller with the same rate. A stale book source makes
  them DEGRADED with `STALE_SOURCE` per source (a brokerage provider past its freshness window counts too); a
  withheld split makes the cash and invested records UNAVAILABLE with `NO_SPLIT` (amount null, not 0); the
  worst FX status behind the total becomes `FX_TODAY_RATE` / `FX_UNKNOWN_1TO1`. The wealth summary, the
  crypto and brokerage holdings and net-worth history (`changeHeadline`, first to last point, percent
  withheld with `SCOPE_CHANGED` when an account was linked or removed inside the window; a window with a
  single point is UNAVAILABLE with `SHORT_HISTORY`, never a zero change) carry the same record. A Dormant
  account is a quiet state and never marks the headline (connection-health S5; finance-framework "What the person
  is told"). The untyped fields are unchanged.
- **Values entered by hand** (`wealth.manual_holdings`, `GET/POST /wealth/manual-holdings`,
  `PUT/DELETE /wealth/manual-holdings/{id}`; the "Entered by hand" section of Accounts; finance-framework C6):
  wealth no provider reads, such as a Steam wallet. Each entry is a label, an amount in its own currency (what
  the person would receive after fees, not what they paid), an as-of date and a convertibility (`Cash`,
  `InEconomy`, `Locked`); reliability is always L3. `ManualWealthSource` (source id `manual`, kind `Manual`)
  converts each entry once with `CurrencyConverter.Convert`, keeping the worst `FxStatus`. A `Cash` entry is
  cash; any other is an "Other" position, so a Steam wallet (`InEconomy`) counts in total net worth and in
  invested, never in cash or the liquid figure built on it. A non-zero reading makes the total and the split
  line it sits in ESTIMATED with `ESTIMATED_VALUE manual`, and its per-source snapshot row ESTIMATED. The
  wealth summary lists the entries as an "other" category. Bank-side charges to the platform stay spending
  (§5); an entry joins the history as a scope change (`linked`, on its creation day: the change across that
  day keeps its amount and withholds the percent with `SCOPE_CHANGED`), and a later edit is a revaluation
  of the same entry. The app's form records the as-of date as the day of the save. A deleted entry is
  soft-deleted (`RemovedAt`): current reads exclude it, and it leaves the history as a `removed` scope change
  on its removal day (`ManualHoldingScopeChangeReader`), so the drop is not reported as a decline.
- **History chart**: daily `net_worth_snapshots` rows, one per (user, UTC date),
  **upserted** — refreshed by every successful account sync (`FirstSyncSnapshotTrigger`)
  and by the 01:00 UTC Hangfire backstop job (`NetWorthSnapshotJob`). The newest point
  therefore tracks the live position through the day. Headline and last chart point can
  still differ by minutes, not by a day.
- **Carry-forward**: a sleeve (banking/brokerage/crypto) whose feed hasn't synced within
  36h, or that drops to exactly $0 from a positive value, is treated as a failed sync — the
  previous day's value is carried forward and the sleeve is listed in `StaleSleeves`
  (`NetWorthSnapshotService`). The baseline is the latest snapshot *strictly before* the
  snapshot date, so a same-day refresh never carries forward from itself.
- **Per-source figures on history rows** (`sources` on `/net-worth/history` and the MCP
  `get_net_worth_history` tool, additive; framework §5.6 step 3): each row lists its sources -
  the three sleeves first, then any other registered source - with the figure the row counted for
  each, its health and its typed reasons. Read through one adapter (`SnapshotSources`): a snapshot
  with `net_worth_snapshot_sources` rows reads health and reasons from them; one taken before those
  rows existed reads the three sleeve columns and `StaleSleeves` (a listed sleeve is DEGRADED with
  `STALE_SOURCE`). A carried-forward or unread sleeve's counted figure is its column (the carried
  value), never the row's own reading, so the sleeves' figures always add up to `totalNetWorth`.
  Figures are USD like the snapshot's totals; a non-USD base converts them at the row's own rate
  (C4). `totalNetWorth` is the sum of every registered source's figure (R8 PR 4): the three
  sleeves as above, and any other source as it read that day - or, when its read failed, carried
  forward from its own previous row (DEGRADED, `STALE_SOURCE`; null figure and not summed only
  when it has no earlier figure). `staleSleeves` is still returned, derived from the sources
  (sleeves only). Stale state everywhere (history and
  hero badges, FIRE, the brokerage history reader, the split backfill) is `STALE_SOURCE` per source.
- **Cash / invested split per snapshot** (`net_worth_snapshots.cash_total`, `brokerage_invested`,
  `crypto_invested`; exposed as `cashTotal` / `brokerageInvested` / `cryptoInvested` / `otherInvested` on
  `/net-worth/history` and the MCP `get_net_worth_history` tool): `brokerageInvested` and
  `cryptoInvested` are the invested positions of each sleeve (the `brokerage` and `crypto` sources'
  readings, crypto by `AssetClassNormalizer.Crypto`, everything else brokerage; stablecoins stay
  crypto, §8 sub-line), `otherInvested` is the sum of every other source's per-source invested
  value, and `cashTotal` is the sum of every source's own cash - so the four always add up to the
  stored total, including after a carry-forward. For the three original sources that equals
  `totalNetWorth - brokerageInvested - cryptoInvested`, and on a fresh capture it is exactly the
  dashboard's `cashUsd` (bank + broker + venue cash, card debt netted, §2). A carried-forward brokerage or crypto sleeve
  carries that sleeve's invested value forward with it; a book source that was stale at capture
  (`BookFigures.IsStale`) leaves the whole split **null**. Null means "no split", never zero:
  the columns are nullable and additive, `totalNetWorth` and the sleeve totals are untouched.
- **Split backfill** (`NetWorthSplitBackfillService`, run by the worker's background catch-up
  `NetWorthSnapshotCatchUpHostedService` after the missed-day backfill - not in the migration, and it
  never blocks startup): fills the split of older rows from the invested positions in
  Risk's `holding_snapshots` (latest run per UTC day, via `IInvestedHistoryReader`): cash is the row's
  own stored total minus that day's Risk-run invested value. The two are captured at different
  moments, so intraday moves can shift a little between cash and invested. That table keeps 180 days (about 2026-07-08 onward at
  the time of writing), so days before it keep a null split. Rows flagged `IsApproximate` or
  with a stale brokerage or crypto source (per-source rows, or `StaleSleeves` on older rows) are skipped (their stored sleeve value is not
  what the positions describe), as is a day that counted a source outside the three sleeves (its invested positions are not in
  `holding_snapshots`, so its value would land whole in cash), as is a day where a sleeve's stored total is non-zero but
  `holding_snapshots` holds no positions for it (a source that failed when Risk ran), so a stale
  book leaves the split null here too. A permanently empty sleeve is not a gap: the nightly capture
  records 0 invested for it even when the previous row has no split. Idempotent and bounded: it fills only null columns, never
  overwrites, and reads at most one history window per user.
- **Inzhur history correction** (Wealth migration `M005_CorrectInzhurNetWorthHistory`, one-off): snapshots
  taken while the Inzhur holdings still held the pre-kopeck values (§1 *Inzhur*, 100× too large) are
  corrected in place. Measured rows: per user, `TakenAt` from the Inzhur connection (`InzhurCredentials.CreatedAt`,
  never before 2026-10-07, when the bug shipped with the initial sync) up to the fixed build's first sync, which
  is the earliest `CreatedAt` of that user's Inzhur ledger rows (the ledger arrived with the fix); an
  `IsApproximate` row in that window is corrected like any other, and a removal never takes more than the row
  holds. The real Inzhur value at `TakenAt` is the
  corrected holdings rolled back through the ledger dated after it: invested = Σ fund `UsdValue` − Σ units
  traded since × the holding's unit value (an asset no longer held uses its own trade price), and cash =
  `UAH Cash` − Σ cash movements since − Σ trade proceeds since. Both are converted at the holdings' own
  UAH→USD rate (Σ `UsdValue` / Σ `NativeValue`). The stored figure held 100× that value, so 99× it comes off
  `BrokerageTotal` and `TotalNetWorth`, the invested part off `brokerage_invested` and the cash part off
  `cash_total`. A null split stays null. A row that carried the brokerage sleeve forward (`brokerage` in
  `stale_sleeves`) holds a copy of the previous snapshot's brokerage total, so it takes exactly the removal that
  previous snapshot took (not a fresh derivation), through any chain of consecutive carries and past the fixed
  sync; a carried row whose total is not that copy, or that holds less than the removal, is left alone. Every
  changed row is first copied with its original values and the
  derivation into `net_worth_snapshots_backup_inzhur_2026_10`, which is kept. The correction is idempotent:
  a row whose backup differs from it is already corrected. Down restores the originals from the backup.
- **Inzhur history correction, restored window** (Wealth migration `M006_RestoreRowsBeforeInzhurInflation`, one-off):
  M005 took the removal off every row from the credential's `CreatedAt`, but the Inzhur *holdings* only reached the
  snapshots at the first sync of the buggy build, so the rows before that never held any Inzhur value and the
  removal was a false dip (owner: 2026-10-07 to 2026-10-11, about $4,855 per row; the 10-12 row, which carried the
  100× value, stays corrected). M006 puts the originals back from `net_worth_snapshots_backup_inzhur_2026_10`,
  matched by `Id`, in `BrokerageTotal`, `TotalNetWorth`, `cash_total` and `brokerage_invested`, for the backed-up
  rows that predate the inflation. The boundary is evidence, not a date list: per user, in `(SnapshotDate, TakenAt)`
  order, the first backed-up row whose original `BrokerageTotal` stepped up from the previous snapshot's (as it
  stood before M005) by at least half of the removal M005 took off it is the first inflated snapshot (a real 100×
  value is one jump of about that size; day-to-day market moves are not), and every backed-up row before it is
  restored. A user with no such step, or whose first-ever snapshot is the backed-up row (nothing before it to show it was
  clean), keeps M005's correction. A row is restored only while it still holds exactly what M005 left; one changed
  since is left alone. Idempotent; the backup table is kept. Down re-applies M005's recorded removal to exactly
  the rows the same rule selects.
- **July 2026 history repair** (verb `repair-net-worth-history [--apply] [--user <guid>]`,
  `scripts/repair-net-worth-history.sh`; `NetWorthHistoryRepairService` over `JulyNetWorthHistoryRepairPlan`,
  one-off, the Owner's rows only): rewrites the 61 stored days 2026-07-01..2026-08-30. Banking: before #531
  (2026-08-31) the Monobank 90,000 UAH credit limit was counted as own funds, so every day takes it off at that
  day's NBU rate (about $2,005-2,027). Brokerage: on 07-02, 07-03, 07-11 and 07-14..07-20 the sleeve was $0 or a
  frozen quote, so it takes positions × prior close (the day's total lands on the plan's `ProposedTotal`; the part of
  the change the credit limit does not explain moves the brokerage sleeve), `stale_sleeves` gains `brokerage`,
  `is_approximate` is true, `fx_status` is at least `TodayRate`, and the brokerage per-source row (when the day has
  rows) is `ESTIMATED` with `ESTIMATED_VALUE` + `STALE_SOURCE` + `FX_TODAY_RATE`. `cash_total` moves with banking
  and `brokerage_invested` with the brokerage move; a null split stays null. A row is matched on the total it held
  when the plan was written: already at the proposed total is skipped (idempotent), anything else - or a missing day
  - makes apply refuse with nothing changed. Default is a dry run that prints every day old against new and writes
  nothing; `--apply` copies the originals (and their per-source rows) into `net_worth_snapshots_backup_july_2026` /
  `net_worth_snapshot_sources_backup_july_2026` first, in the same transaction as the rewrite, and never re-backs-up a
  row, so the backup keeps the originals.
- **Chart stack and change figures** (frontend, `dashboard.computed.ts`): once any charted day
  has a split (all three fields non-null) the stacked area chart is **Cash / Brokerage /
  Crypto**, plotted straight from the snapshot's split, so each split day's bands add up to
  its stored `totalNetWorth` (a negative cash band is drawn as it is). A charted day with no split is
  never dropped and never drawn as zeros in the three bands: it is one neutral **No split** band
  carrying the day's total (its sleeves summed, with the carry-forward below), so the stack top is the
  total on every day and a long range shows the split only where it exists. A window with no split
  day at all keeps the old Banking / Brokerage / Crypto sleeve stack. The figure under the headline
  is labelled **Change** (last minus first `totalNetWorth` in the range, in amount and percent): it
  is a change in net worth, savings and cash included, not a return. There is no separate
  invested-change line: the chart's bands carry the split instead, named in the chart's legend
  (Home's "Where it is" bar: each band holding money with its value and its share of the money held -
  the bands above zero - on the day shown; a band below zero has no segment and is listed under the
  bar with its value), and
  contributions vs growth (below) sit in the Accounts brokerage and crypto sections. The twelve-month
  projection is untouched (built from savings, not from this line; §11); it is shown on Breakdown.
- **Scope changes hide the change percentage**: `/net-worth/history` also returns `scopeChanges`
  (`source`, `kind` = `linked` | `removed`, `at` date, UTC) - the accounts or connections that
  entered or left the book on or after the first returned snapshot, collected from one
  `IAccountScopeChangeReader` per module (bank accounts, IBKR / IBKR Flex / Inzhur credentials,
  exchange credentials). The MCP `get_net_worth_history` tool does not return it. When any change
  falls between the window's first snapshot and the figure shown (the scrubbed day while
  scrubbing), the **Change** line keeps its amount, drops the percentage and shows "Includes newly
  linked accounts" (or "…removed accounts") instead: linking an existing account grows the book
  without any money moving, so a percentage over it misleads. Removal is detected for bank
  accounts only - their last update stands in for the deactivation time, so a later write to an
  already-deactivated account reads as a removal - because credentials record no deactivation time;
  per-source rows (R8) resolve it. A relinked IBKR / Flex credential counts as linked (its
  `CreatedAt` is re-stamped).
- **Brokerage contributions vs growth** (S1; `GET /api/v1/wealth/brokerage/growth`, the Accounts brokerage section's
  "Performance" card; finance-framework M2 and M4): the brokerage sleeve (IBKR + Inzhur, idle
  broker cash included - `brokerage_total`) from the first snapshot that holds brokerage value (`seriesStart`;
  the daily value series starts there, 2026-06-30/07-01 for the live book) to the latest. The figures run from
  `from`, which is `seriesStart` unless a provider linked on that first close moves it to the next close (§10);
  the card's title names `from`.
  - **Flows.** `IBrokerageFlowReader` reads the cash rows the brokers report (`BrokerageCashTransactions`)
    and classifies them per provider by type, never by sign alone (`BrokerageFlowClassifier`): deposits and
    withdrawals are external flows; dividends, interest, bonuses, fees and taxes are return (income, fee,
    tax) and so count as growth; Inzhur's dividend or distribution *payment* (income paid out of the account)
    and its *bonus withdrawal* (a bonus is growth until it is withdrawn) are withdrawals. Trades and currency conversions move money inside the scope and are not flows; an unknown
    type is left out, not guessed. Each row converts to USD at **its own date's rate**
    (`IHistoricalExchangeRateService`, §3) - today's rate would read a currency move as growth; a row converted
    at a fallback rate marks the figure `FX_TODAY_RATE` / `FX_UNKNOWN_1TO1`. Rows on or before a provider's
    link day are history its linked value already holds and are skipped.
  - **Split.** `growth = end - start - newlyLinked - contributed`, where `contributed` is deposits less
    withdrawals and `newlyLinked` is the value a provider brought when it was linked inside the window (the
    stretch §10 bridges; neither paid in nor earned). `income`, `fees` and `taxes` break the growth down; the
    remainder is market movement. `moneyWeightedReturn` is Modified Dietz over the window (a deposit counts
    from the start of its day; not annualised), carried in the headline record (`MODIFIED_DIETZ`, scope
    `sleeve:brokerage`, percent in percentage points). `timeWeightedReturn` is the time-weighted return over
    the same closes and flows (finance-framework M3, the Book vs SPY method), null while the split is withheld
    or while value moved with no recorded flow. With both, the card adds the timing gap (finance-framework P8):
    "your investments returned TWR; your money earned MWR; the difference is the timing of your deposits and
    withdrawals". Both are rates, so the difference is unaffected by the base-currency conversion.
  - **No contributions recorded yet.** While a linked provider has never reported a deposit or withdrawal
    (`sourcesWithoutFlows`; IBKR until the Flex Query includes *Deposits & Withdrawals* and the backfill runs),
    every one of its deposits would read as growth, so the split is withheld: `contributed`, `growth` and the
    return are null (never 0), the start and end values stay, and the headline is UNAVAILABLE with
    `UNKNOWN_FLOW` naming each provider. The section says "No contributions recorded yet for <provider>".
  - **Base currency.** Computed in USD; the controller converts every amount at today's rate to the profile's
    base currency like the wealth summary, and the headline names that rate (`FX_TODAY_RATE`) for a non-USD base.
    The rates are untouched.
- **Brokerage realized and unrealized P&L on capital in the window** (issue 982; `GET /api/v1/wealth/brokerage/pnl`, the
  Accounts brokerage panel's three rows above "Book vs SPY"): the gain figures on the capital in the window, over
  the growth split's window (`from` to `to`). **Capital in the window** (the API's `netDepositedUsd`; the row reads "Capital in the window", not "net deposited") = the window's opening market value + value of providers
  linked inside it + deposits less withdrawals (`GetSleeveGrowthQuery`'s `startValue` + `newlyLinked` +
  `contributed`). The opening value is market value, so when the series opens after the account was funded it
  already includes earlier market gains: this is the base the percentages divide by, not strictly money put in. It is null, with `sourcesWithoutFlows` naming why, while a provider's flows are unknown.
  **Realized** is the average-cost walk over the persisted fills (the `BrokerageCostBasisReconciler` convention:
  a buy costs `quantity x price - commission`, a sell gains `quantity x price + commission` over the released
  average cost; each fill converted once through `CurrencyConverter`), summed over the sells dated strictly after
  `from` (the opening day; the opening value already includes that day's activity, as `MeasureWindow.FlowsWithin` counts flows), closed positions included, cash and currency-conversion trades excluded. A symbol whose fills do not
  explain its history (a sell with nothing open, or an open quantity that is not the held quantity) is left out and
  named in `unavailableSymbols`, never estimated: the figure is then PARTIAL (no percent) or, with nothing
  measurable, UNAVAILABLE ("Basis unavailable"); no fills at all is UNAVAILABLE, fills with no sell in the window is
  a real zero. **Unrealized** is value minus cost over the positions whose basis the fills verify (the
  `Verified` basis state); the broker's own average cost is not used. PARTIAL carries `measured` / `total`
  positions, `coverage` (the share of value that is verified) and the unverified symbols, and no percent; only a
  COMPLETE figure with a known capital in the window carries `percentOfNetDeposited`. The two figures are parts of a gain
  on cost, not the change in value over the window (unrealized is a point in time against cost). Computed in USD,
  converted to the base currency at today's rate by the controller.
- **Crypto contributions vs growth** (S2a, S2b, S2c; `GET /api/v1/wealth/crypto/growth`, the Accounts crypto section's "Crypto performance"
  card, the same component as the brokerage one; finance-framework M2
  and M4): the same split, handler and response as the brokerage one, over the crypto sleeve - the venues
  (Binance, Revolut X; no self-custody) at `crypto_total` from the daily snapshots, with only the crypto
  source's own staleness reaching the headline (scope `sleeve:crypto`).
  - **Flows.** The venues' money movements are walked during the holdings sync (at most hourly, from a cursor
    on the exchange credential that starts at the first link day, `FirstLinkedAt`, which a reconnect never moves; a pending
    movement holds the cursor so it is read again once settled; a refused walk leaves the cursor and the holdings
    sync succeeds). The movements are stored raw as `CryptoFlowEvents`, insert-only and unique per venue event.
    A run can read only part of the gap (Revolut X reads at most twelve 30-day windows, Binance one
    source of one day-long window per run), so a venue's flows count as known only once the cursor is within two
    days of now. Binance: completed fiat deposits and
    withdrawals (`fiat/orders`, a deposit at its indicated amount, a withdrawal at what left) and card buys and
    sells (`fiat/payments`, at the fiat source amount), each with its fee. A run makes one such call, rotating
    through the four (orders in, payments in, orders out, payments out) over one day-long window; the cursor
    moves a day only after all four have read it. The `fiat/payments` request weight is unverified. Binance's
    coin deposits and withdrawals (`capital/deposit/hisrec`, `capital/withdraw/history`) are walked on a cursor
    of their own (`ChainFlowsWalkedTo`), both read over one window of under 90 days per run, with the chain hash
    (`txId`) and network kept: a deposit once credited (status 1, or 6 credited but locked), a withdrawal once
    completed (6), at its `amount` with the `transactionFee` as its fee; a pending one holds the cursor for up
    to 30 days; a transfer with another Binance account (`transferType` 1) is marked `binance_internal`.
    Revolut X: completed `receive` and `send` transfers (`/transactions`) and `reward` (staking income, a separate request per window: a rejected one is skipped with a warning, so that income stays in the market remainder; rewards paid before this release are not fetched for a credential whose flow walk already passed them, and stay in the market remainder until a separate backfill), with the other side's account type
    kept (`revolut` = the owner's own Revolut app, `external_*` = outside); a coin transfer with an
    `external_crypto_wallet` (or `external_crypto`, the spelling a live send reported) also reads its details (`/transactions/{id}`) for the chain hash and network, and a
    send whose fee is named in the sent coin is stored at what went on chain with that fee apart.
    S2c adds Binance's earn and
    dust history, read with the window's last lane (one day, once per window, best-effort: a call the key is not
    permitted to make (HTTP 401, or a 403 with Binance code -2015; any other failure, including another 403, throws and the window is read again) is skipped with a warning, so its income stays in the market remainder): Simple Earn flexible
    and locked rewards, `assetDividend` distributions and airdrops (rows whose text names Earn are skipped, as the
    Earn calls already count them; unverified against a live row), and `asset/dribblet` dust conversions to BNB.
  - **Classification** (`CryptoFlowClassifier`, at read time): fiat in, a card buy and a transfer in are
    external inflows; fiat out, a sell for fiat and a transfer out are external outflows; the fee is a fee
    (return). A buy paid from Binance's own fiat balance (`Cash Balance`) moves nothing across the sleeve's
    edge, so only its fee counts. An earn reward, a staking reward and an airdrop are income (return, in the
    asset received), never money put in; a dust conversion moves nothing and counts only its BNB service charge as
    a fee. Spot trades (their principal; a Binance commission books as a fee, below), Convert, Earn subscribe and redeem and Revolut X `stake` and `un_stake` are internal and
    record nothing. An income or fee leg the venue could not price drops out of the split without marking the
    flows unknown. Fixture 19 at EURUSD 1.10: a EUR 500 Revolut X receive from `revolut` and a
    EUR 100 card buy with a EUR 2 fee read +660 contributed and -2.20 fees. The other side's account type is kept raw
    (`CounterpartyRef`); the sleeve reads both `revolut` and `external_*` as external.
  - **Binance spot trade commission.** A fill's `commission` / `commissionAsset` (`/api/v3/myTrades`) is kept on the
    stored trade (`Fee`, `FeeAsset`, `FeeUsd`) and books as a fee (return) on the fill's day, never as market
    moves. `FeeUsd` is valued when the fill is synced: a stablecoin at par, the traded asset at the fill's price,
    any other asset (typically BNB) at the close of its daily `klines` candle for the fill's UTC date (one price call
    per asset and day). A fee on a pair Binance does not list (HTTP 400) stays unvalued and books nothing (it stays
    in the market remainder). A price call that fails transiently (429, 5xx) stops the trade walk at that fill: the
    fills before it are stored and the cursor resumes from it on the next sync. Fills stored before this release carry no
    fee and are not backfilled. Cost basis includes it: a buy's `FeeUsd` joins the lot's cost, a sell's reduces
    realized P&L. Fixture 14: 0.005 BNB at 600 = a 3.00 fee. Revolut X trade fees are not read (they need
    `/orders/{id}`, a read not made today) and stay in the market remainder.
  - **Transfers between venues** (`CryptoTransferMatcher`, at read time). A coin one venue sent and another
    received is a move inside the sleeve, not money in or out: the pair books no flow, only its cost as a fee
    on the send's day (what left the sender, its own fee included, less what arrived). A pair matches on the
    same chain hash (a hex hash lowercased with one leading `0x` dropped; a base58 hash as given; a Binance
    "Off-chain transfer" id never matches another venue), the same coin, opposite directions and the received
    no more than the sent, at any distance in time. When either side has no hash, it matches on the same coin,
    the same network where both name one, the receipt from an hour before to 24 hours after the send, and the
    shortfall within the reported fee plus 0.5% of the amount moved - and only when each leg is the other's only
    candidate (an ambiguous pair stays unmatched). Both legs must fall after their venues' link days.
    Between the send's close and the receipt's day the coin is held by neither venue, so the sleeve's daily
    value adds it back as in transit, at what arrived and the send's price. Fixture 12: Revolut X holds 20 SOL
    at 150 and sends 10.05 (fee 0.05) at 23:50; Binance credits 10.00 at 00:20 with the same hash. The send's
    close is 1,492.50 held + 1,500 in transit = 2,992.50 (-0.25%, the fee), the next day 0.00%; contributed 0,
    growth -7.50 (without the in-transit value the days would read -50.25% and +100.50%). A send no venue has
    received counts as in transit while the other venue's walk has not read 24 hours past it, and as an
    external outflow after that. An unmatched transfer leg read as external while another venue is linked marks
    the growth headline `UNMATCHED_TRANSFER` (ESTIMATED) for its venue: fixture 13, a Binance deposit of 500 USDT
    no send matches, is +500 contributed, provisionally, never growth.
  - **Valuation.** A fiat movement converts at its own date's rate, as brokerage cash does. A crypto transfer
    is valued at the venue price taken when it was read: exact when read on its own day, `FX_TODAY_RATE`
    otherwise (a catch-up walk over older transfers). A transfer the venue could not price leaves its venue's
    flows unknown.
  - **Withheld.** A venue's flows are unknown (`sourcesWithoutFlows`, `UNKNOWN_FLOW <venue>`) until its walk
    has caught up to within two days of now - for Binance, both its fiat walk and its coin walk (its fiat legs
    alone would read a coin deposit as growth) - and again while a cursor is more than two days behind (a long
    catch-up, or a pending movement), or while one of its movements could not be priced.
- **Chart gaps and scrubbing** (frontend, `dashboard.computed.ts`): the dashboard's stacked
  chart additionally carries a sleeve's last drawn value forward over a snapshot where it reads
  exactly 0 (negative banking values are drawn as they are). While a pointer scrubs the chart,
  the hero figure is that charted stack total at the point and the delta runs from the charted
  total at the window start, so figure, delta and chart agree; at rest the hero is the live
  headline and the delta runs between the first and last snapshots' `totalNetWorth`.
- **Backfill** (`NetWorthSnapshotBackfillService`, on boot): fills missed days with
  *current* balances — a downtime gap renders as a flat line, not real history.
- **Historical reconstruction** (`BackfillNetWorthHistoryCommand`, admin-triggered, one-off):
  distinct from the boot backfill above — reconstructs banking-only net worth for the gap
  *before* a user's earliest real snapshot, by walking each active bank account's current
  balance backward one day at a time through its own synced transactions
  (`balance_on(d-1) = balance_on(d) - ownEffect(d)`), converting each day's native balance
  to USD via `CurrencyConverter.ToUsd`'s **current** rate table (§3) — not the historical
  rate on the reconstructed date. `ownEffect` flips sign for a `credit` (liability) account,
  since a debit there grows the amount owed instead of shrinking a balance (§2). Every
  inserted row has `BrokerageTotal = CryptoTotal = 0` (brokerage/crypto leave no ledger to
  walk) and `IsApproximate = true`, distinguishing it from a real or upserted snapshot. A
  row is only ever inserted for a date strictly before the earliest real snapshot and into a
  `(UserId, SnapshotDate)` slot not already occupied (`InsertMissingAsync`) — idempotent,
  never overwrites an existing row. Each account's reconstructable range is bounded by its
  own earliest synced transaction, so an account connected partway through the gap
  contributes only from that date onward.

### Net-worth bridge (M5, `GET /net-worth/bridge`)

`GetNetWorthBridgeQuery` splits End − Start between the first and last `NetWorthSnapshot` dated
`from`..`to` (both optional) into the framework's lines (finance-framework §3.3) and hands them to the
`NetWorthBridge` engine, which forms the investment return and the residual. Every line is USD until the
controller applies the base currency. Where each line comes from:

- **Savings**: the honest net of §5 (`IHonestMonthlyFlowReader.GetWindowNetAsync`: the flow breakdown's
  income less spending, counterparty and transfer corrected) over the days after the opening close through the
  closing one. The breakdown's invested bucket (bank money sent to a broker) is not savings: it reaches the
  sleeve as a contribution and the two meet in the residual, netting to zero for a transfer between two parts in
  scope. Each account counts from its link day (`BankAccount.CreatedAt`) to its removal day (`UpdatedAt` of an
  inactive row): a transaction dated before the link is imported history whose balance reaches the bridge as
  newly linked, and one dated after the removal belongs to a balance that left as unlinked, so neither is savings.
  An account the breakdown cannot place keeps all its transactions.
- **Investment return**: each sleeve's own growth split (`GetSleeveGrowthQuery`, brokerage and crypto, over the
  same window): market = growth − income + fees + taxes, so the engine's market + income − fees − taxes is that
  growth again. A sleeve whose flows are unknown contributes nothing (its whole change stays in the residual) and
  marks the bridge `UNKNOWN_FLOW <source>`; its `UNMATCHED_TRANSFER` reasons carry through. Rate moves inside a
  sleeve stay in its market line.
- **FX translation**: each active non-USD bank account's balance, walked back from today through its settled
  transactions (a day's close holds that day's transactions, as the history reconstruction walks it), translated
  over each stretch between two banking closes as the balance at the stretch's end × (its end rate − its start
  rate), at published rates (`PublishedRateLookup`). A `credit` account's translation enters negated (§2). A
  stretch a link bridged (below), and every stretch before the account was linked (`BankAccount.CreatedAt`), is
  left out; a stretch with no published rate at either end leaves its move in the residual.
- **Revaluation**: the change of the part of the snapshot outside the banking, brokerage and crypto columns (the
  manual values).
- **Newly linked / unlinked**: a link or removal day (`IAccountScopeChangeReader`, each reader naming the part it
  moves) bridged on the banking or manual series by `ScopeLinks`: the stretch across it is the linked value, that
  stretch's own savings and rate moves included, positive into newly linked, negative into unlinked; a part that
  held nothing at the opening brings its first value in as newly linked, and a part a removal left empty takes its
  last value out. The sleeves' own `newlyLinked` adds the same way, and so does a sleeve's first (or last) value
  when a brokerage or exchange link, not a deposit, filled (or emptied) it inside the window.
- **Residual**: End − Start − all of the above, always returned. It holds what no line reads: an account removed
  inside the window (it is no longer read, so its moves before the removal), cash spent from or paid into a source
  the breakdown does not cover, a snapshot day whose rate differs from the published one, and the brokerage-bound
  transfers above when only one side is in scope. Above 0.2% of the start value it sets `residualAboveTolerance`
  and the bridge is DEGRADED (`RESIDUAL_ABOVE_TOLERANCE`).

Quality and reasons merge the two end snapshots' own (stale, estimated, FX), `SCOPE_CHANGED` when any link
touched the window, the sleeves' `UNKNOWN_FLOW` / `UNMATCHED_TRANSFER` and the residual flag. Fewer than two
snapshots return every amount null, UNAVAILABLE with `SHORT_HISTORY`.

**Base currency** (`NetWorthBridgeController`): the start converts at the opening date's published rate and the
end at the closing date's, as the history rows do (§3); every line between them converts at the closing rate,
and the FX line also carries the start's re-statement, start × (closing factor − opening factor), so the lines
still sum to the converted End − Start. A date with no published rate takes today's (`FX_TODAY_RATE`). The
tolerance flag stays the USD one.

**Home's two lines** (`NetWorthBridgeUtils.summary`, presentation only): Home reads the same response as
two lines and a total - *You saved* (savings) and *Markets* (investment return, without the currency effect) -
and *Change*, End − Start. The currency effect (FX translation), revaluation, newly linked, unlinked and the
residual are not lines there: they stay inside the Change total, and when together they are 1 unit of the
currency or more a note under it names them ("Includes +$350 from currency moves, accounts linked or removed,
revaluations and moves not yet explained."). The currency effect is visible on Breakdown only, as its own
*Currency moves* row. Nothing is recomputed or stored: the lines are the bridge's own amounts, so the two lines
plus the note still add to the Change. Home carries no badge for the bridge: when its
quality is not complete or the residual is above tolerance it shows one sentence that the figures are estimates, with
a link to Breakdown, where the waterfall says why. The full statement, every line and the
residual's own row, is the waterfall on Breakdown (`/dashboard/breakdown`); Home's "Full statement" link opens
it on Home's window.

## 5b. Book drawdown (risk re-measurement, #700)

The risk layer enforces the owner's recorded maximum drawdown (IPS `MaxDrawdownTolerancePct`, whole
percent; the risk layer compares fractions). "Drawdown" here is the book's fall from its highest point
in the lookback window (`RiskOptions.DrawdownLookbackDays`, default 365), **neutral to money moving in
or out** - peak value against current value would read a withdrawal as a loss.

- Source: `holding_snapshots` (per-position quantity and `UsdValue`, converted to USD at capture) within
  the window, plus the live book as the latest capture. Captures are grouped by `CapturedAt`.
- Each step between two consecutive captures revalues the quantities held at the EARLIER capture at the
  LATER capture's prices; that over the earlier value is the step's return. Step returns chain into a
  growth index; the drawdown is the index's fall from its peak. A position bought between captures adds
  nothing to the step that bought it; one sold or gone stops contributing (held flat in its last step).
- Split / reorganisation guard: a position whose value is about unchanged (<2%) while its quantity moves
  by more than 10% is treated as flat for that step, not as a price move.
- Fewer than two captures (no history yet) means no measurement and no enforcement.
- Violation: `MaxDrawdown`, subject `BOOK`, observed and limit as fractions, excess USD on the book's
  value at its peak. Acknowledgement works as for every rule where higher is worse.

Accepted approximations: invested holdings only (cash and banking balances are not positions in the
snapshots, so the measure is the invested book's decline, not net worth); snapshot cadence bounds how
fast a fall is seen; a position with no snapshot price at a capture is dropped from that step; the
split guard is a heuristic. The tolerance lives on the IPS, so it is checked whether or not a risk rule set exists.

### Risk statistics (M8)

Volatility, downside deviation and max drawdown over a scope are computed by the measure engine
(`RiskStatistics`, finance-framework §3.4) from the scope's flow-neutral time-weighted returns, never from raw
balances: a deposit or withdrawal is not a gain, a loss or a swing. Monthly observations are annualised by
√12; volatility is the sample (n − 1) standard deviation; downside deviation averages the squared shortfall below
0 over all observations (empyrical's definition, not below-target-only). The three-year figure needs 36 monthly
returns and is "not enough history" until then; a series too short for any figure, a zero or negative opening
value, a missing month or an invalid input yields a typed reason, never `0`. The
holdings-based current drawdown of section 5b is a separate measurement of the invested book and keeps its rules.

**Risk panel (#1493).** The brokerage panel on Accounts shows volatility, maximum drawdown, beta against SPY, the
top-1 and top-3 position weights and the crypto share (`GET /radar/risk-picture`), each with a one-line explanation
and its basis. Volatility and maximum drawdown are `RiskStatistics` over the same bridged, flow-neutral brokerage
series the book-vs-SPY return uses (section 10). Beta (`MarketBeta`) is the sample covariance (n - 1) of the book's
monthly M8 returns with SPY's monthly adjusted-close returns (the same M8 month-end rules), over the months both
have, divided by SPY's sample variance; fewer than two shared months, or a SPY that did not move, is a typed reason,
never `0`. The panel states the months behind each figure. Weights are the invested positions at current value over
the whole book including cash, a symbol on several venues counted once: the denominator the stored position cap is
compared against. The panel states the stored position flag (`MaxPositionWeightPct` of the current risk rule set; none
stored is said so) beside the top-1 weight and marks a weight above it. Maximum drawdown is shown beside the IPS
`MaxDrawdownTolerancePct` when set, and as "tolerance not set" when it is NULL (this surface never sets it). Nothing is
stored, and an ETF is one symbol (no look-through).

**Concentration history (#1534).** `GET /radar/risk-picture/history` charts, over the last two years of stored
`risk.HoldingSnapshots` and `wealth.NetWorthSnapshotSources`, the top-three share, the crypto share and the cash
share, each as one reading per UTC day (the day's latest capture). Unlike the weights above, the top-three and crypto
shares take the **priced invested book** (positions with a USD value above zero, a symbol on several venues counted
once) as denominator, cash excluded; the panel says so. Cash share is `(total - invested) / total` over the brokerage
and crypto snapshot sources of that day, so it is the book's idle cash, not the net-worth cash. It is read through
`SnapshotSources` and left out (the day carries no cash share, never an estimate) when either source was carried
forward, has no row or lacks a total or invested figure. The IPS targets drawn as reference lines are the stored
statement's Crypto and Cash sleeve targets (`TargetPct` / 100, summed per canonical class); top-three has none.
A day with no priced position is skipped, and fewer than two days is a typed `NotEnoughHistory`, never a line.
Nothing is stored and no detector reads it.

## 8b. Rebalance and cash-deployment advice (one engine, #1492)

`PortfolioAdviceEngine` (Research module) answers "what to trade" and "what to do with idle cash" in one pass from
one stored investment policy (the IPS version carried by the allocation-drift read) and the stored risk rule set. The
rebalance proposal and the cash-sweep proposal both come from it (`ActionTicketsGeneratorJob`), so they cannot point
opposite ways for the same inputs. It holds no policy values: sleeve targets and bands are whatever the stored IPS says.
No new money math: the same percent-of-book to USD conversion and sleeve arithmetic as before, in one place.

- **Cash floor.** The in-book floor is the larger of the risk rule's `MinCashBufferPct` and the IPS cash sleeve's
  minimum weight, each times the book total. `MinCashBufferPct` is stored as a **fraction of the book (0 to 1)**, not a
  percentage; reading it as a percentage is what produced the "$9 buffer" of 2026-10-31.
- **Off-book buffer.** The 3-month emergency buffer is held off-book by the ruling of 2026-10-29. It is not in the
  book's cash and is not added to the floor; the floor above is the in-book policy cash only.
- **Deployable cash** is the book's cash above the floor, and zero while the same pass orders "buy Cash". With the cash
  sleeve under its band the floor exceeds the cash held, so deploy and buy-cash cannot both be advised.
- **Degenerate buffer.** A stored buffer below 1% of the book (`PortfolioAdviceEngine.MinPlausibleBufferFraction`), or
  no risk rule set, is reported as "cash buffer not set". It is never used to recommend deployment, and a standing
  cash-sweep proposal is withdrawn.
- **Stated basis.** Both proposals name the IPS version, the risk rule set version and the buffer used ("IPS v4, risk
  rules v3, cash buffer $700").
- Stale book reads still produce no advice either way (unchanged, #1266).

## 9. Known approximations (accepted)

- Everything is UTC; no user-timezone normalization of transaction dates or month edges. The one exception is
  display: the Transactions list groups rows under the viewer-local calendar day (`TransactionGroupUtils.dayKey`),
  matching the detail drawer; a bare `YYYY-MM-DD` is kept as-is. No total or window uses it.
- Unknown currencies convert 1:1 (§3).
- A pending transaction and its posted twin can both be active between the twin's arrival
  and the account's next sync — a transient double-count window of one sync cycle.
- A hold that settles with a materially different amount or description than it was
  authorized with produces a new posted row; the stale pending twin is only retired if
  the amount+description reconciler key still matches.
- Backfilled snapshot days are not historical truth (§8).
- Book and sleeve benchmark-relative figures are equal-weighted across theses, not weighted
  by position size (§10).
- Historically reconstructed net worth (`IsApproximate` rows, §8) is banking-only —
  brokerage and crypto are always $0 on those rows — and uses today's FX rate for every
  reconstructed day, not the rate on that day.
- Revolut X fills quoted in a non-USD fiat are converted at the current FX rate, not the
  fill-date rate (§1 "Crypto venues").
- Brokerage TWR and contributions vs growth (§8, §10): the market move on a provider's link day is lost
  into the "newly linked" line (one or two days, bridged as capital). The link day is the credential's
  `FirstLinkedAt` (set once; M016 backfilled it from the earliest of both IBKR credentials' `CreatedAt` and the first stored IBKR cash row or trade), which a relink of an IBKR / Flex credential never
  moves, so deposits between the first link and a relink stay contributions, and a relink no longer moves the link
  day in the brokerage growth query or the Book headline nor raises `SCOPE_CHANGED` there. Known gap:
  `BrokerageScopeChangeReader`, used only by the net-worth history query, still reads the re-stamped `CreatedAt`. A credential relinked before M016 with no earlier synced row keeps its
  relink day (the earlier link is not recoverable). A removed
  provider is not seen (connections record no deactivation time); its value leaving reads as a loss unless a
  withdrawal was recorded. Inzhur's link day is its credential's `CreatedAt` (Inzhur credentials have no
  active flag).
- A Revolut X fill landing in the sub-second gap between the sync's walk cut-off and its
  balance read is seen by the balance first, so the ledger books it as unpriced quantity and
  that holding's cost basis stays null until the position is next closed.
- **Coverage holes (#1238).** A bank account can sync successfully and still not carry the person's day-to-day
  spend (the Revolut credit card is not exposed by TrueLayer, so card spend moved to an account we never see). The daily
  `CoverageSentinelJob` watches each open account's weekly (Mon-Sun, UTC, USD-converted) debit spend in the
  day-to-day categories (food and drink, transportation, general merchandise, entertainment, personal care): when
  two or more complete weeks fall under 20% of the trailing 13-week median (at least 6 weeks of history, a median of
  at least $20 a week, a successful sync in the last 3 days) it raises a `CoverageGap` alert and records a
  `coverage_holes` row (`From` = Monday of the first quiet week, `To` null while open). The hole closes when two
  consecutive complete weeks are no longer quiet (at or above 20% of the opening baseline) and the account's sync is succeeding. A hole whose account (or its person) is closed ends with the latest complete week, and its alert
  resolves.
  - **Where a hole starts.** The same two-week rule decides both ends. The gap runs back from the latest complete week
    over the quiet weeks, and a busy week inside it (a stray purchase) does not end it when two quiet weeks follow that
    busy week; two busy weeks in a row do. The start is the earliest quiet week reached that way (judged against the
    median of the 13 weeks before it), never a busy week, never before the account's first daily spend, at most 26
    weeks back. Before this rule the run had to be unbroken, so one purchase week inside a long gap left the weeks
    before it outside the hole and the estimates still trained on them.
  - **Repairing a hole recorded late** (verb `repair-coverage-hole-start [--apply] [--account <guid>]`,
    `scripts/repair-coverage-hole-start.sh`; `CoverageHoleStartRepairService`, one-off): for each open hole it walks
    back from `From` with the hole's own stored baseline and the rule above, and moves `From` to the first quiet week
    reached (only earlier; a closed hole and a hole already at its first quiet week are left alone). A dry run (the
    default) prints old against new and writes nothing, not even the backup; `--apply` copies the original rows to
    `bank_sync.coverage_holes_backup_start` (a row already backed up is never copied again), then moves the starts in
    one transaction. A second apply changes nothing.
  - **What reads holes (`ICoverageHoleReader.GetHolesAsync`).** A month a hole touches is *missing data*, never a
    cheap month, wherever spend is read to learn something:
    - the monthly estimates (section 13) skip it from the history they learn from, and the month being viewed carries
      `spendIncomplete` when a hole touches it, so its spend reads as what reached the app, not as thrift;
    - `ProjectionInputsReader`, the one reader behind the 12-month projection, the FIRE projection, goals progress, the
      cashflow profile, the monthly income lens and the financial profile, drops those months from the complete months
      its medians and savings path are taken over; with fewer than three months left
      there is no savings path and nothing is projected, which is the honest answer while the card is unseen;
    - the MCP `get_cashflow_report` marks such a month `coverageGap` and its outflow is incomplete (holes are looked up
      over the whole months returned, so one in a partial edge month counts).

    A failed hole read fails the read that needed it; no reader falls back to treating the period as covered.

    The dashboard's own windows, the transaction ledger and the net-worth bridge's savings line report what was
    recorded and do not consult holes.

## 10. Benchmark-relative track record

Whether the book, a sleeve or a thesis is beating the S&P 500 (fs-699). The figures are
return percentages, not money, but they sit next to cost basis, so their rules are here.

- **Source.** Only the persisted paired thesis event series is read: each `ThesisEvent`
  carries the subject price and the SPY price captured at the same moment (`Created`,
  `Snapshot`, `Closed`, …). No quote is fetched to compute a row. Points still
  `PricesPending`, missing a price, or paired with a benchmark other than SPY are skipped.
- **Materialized, not ad hoc.** The weekly `ThesisTrackRecordSnapshotJob` computes one run
  per user after appending that week's snapshots and stores it in
  `research.benchmark_relative_records` (one run per UTC day, replaced if the job runs twice).
  `GET /api/v1/research/theses/track-record` and the `get_benchmark_track_record` agent tool
  read the latest stored run and never recompute it. Nothing is backfilled: rows start with
  the first weekly run after deploy.
- **Returns.** Per thesis and window: subject return and SPY return between an opening and a
  closing point of the series, and excess = subject − SPY in percentage points. The math is
  `ThesisPerformanceCalculator`'s, so these figures agree with `get_thesis_performance`.
  Every thesis with a series counts, including closed and deleted ones, so the record has no
  survivorship bias. A closed thesis's closing point is its `Closed` event.
- **Horizon (pinned 2026-11-15).** The S&P 500 comparison is judged on two headline windows,
  rolling 12 months (`1Y`) and since inception. Their rows carry `headline = true` and the
  response lists them in `horizon.headlineWindows`. `1M` and `3M` stay on the record as
  context, so a short bad stretch is visible without judging the strategy on it. The
  sustained-underperformance alert is a separate rule with its own configured window
  (`ThesisTrackRecord:RelativePerformance:Window`).
- **Windows.** `1M`, `3M`, `1Y`, and since inception. The closing point is the latest point.
  A thesis that ended inside a trailing window contributes the part of the window it was live
  (window-start anchor to its `Closed` event, the benchmark over the same span), and its stored
  `FromTimestamp` / `ToTimestamp` show that actual span; dropping it would reintroduce survivorship
  bias. A thesis that ended before the window start is uncovered for that window.
  The opening point for a trailing window is the latest point at or before
  *window start + 3 days*. Snapshots are weekly, so this grace keeps a window within a few
  days of its nominal length. Since inception opens on the first point. If no point
  qualifies, the row is stored with `covered = false` and null returns. It is never
  stretched or zero-filled.
- **Book and sleeves.** Both are the **equal-weighted** mean over the covered theses in scope,
  each thesis counting once. They measure thesis selection against SPY. They are not a
  money-weighted return of the portfolio. A thesis's sleeve is the asset class of its
  largest held position in the canonical book figures. A thesis whose ticker is not held
  goes to the `Unheld` sleeve. If the brokerage or crypto holdings are stale, the whole run is
  skipped, because sleeves would be misfiled.
- **Net-of-cost gate (#688).** `netExcessReturnPct` subtracts the configured round-trip cost
  and tax (`ThesisTrackRecord:Friction`), so it is stored only when the thesis ticker is a held
  brokerage position whose cost basis the reconciliation marks `Verified`. Otherwise it is
  null and `netGate` gives the reason: `Unverified` (held but not verified), `NotHeld`, or, on
  a book or sleeve row, `Incomplete` (at least one covered constituent is not verified).
  Gross excess is always stored.
- **Sustained underperformance.** A row underperforms on a run when its excess is at or below
  −`ThresholdPct` (default **5** pts). `underperformingRuns` counts consecutive weekly runs
  that underperform, and it resets on any run that does not, including an uncovered one.
  When the count reaches `SustainedRuns` (default **4** runs, about a month) the row is
  flagged `sustainedUnderperformance`. For book and sleeve rows of the rule window (default
  **3M**), the flag raises a `RelativeUnderperformance` alert. One alert stays open while the
  condition holds. It resolves when the row recovers or the sleeve disappears. After it is
  dismissed or resolved, it does not reopen within 20 days. Thesis rows carry the flag but
  raise no alert, because a thesis-level relative breach is what a `relative_return`
  invalidation trigger is for. Settings:
  `ThesisTrackRecord:RelativePerformance` (`ThresholdPct`, `SustainedRuns`, `Window`).

### Ledger scoreboard (MCP `get_ledger_scoreboard`, weekly brief, #986)

- **One decision-value rule, on the server.** `RecommendationValue` holds it: excess = name return −
  S&P 500 return over the 30 days after the decision (the outcome job, #1069). The owner's
  `decisionValuePct` is the excess where the decision kept or added the name (a confirmed Add or Hold,
  a rejected Trim or Exit) and its negation where it reduced or declined it (a confirmed Trim or Exit,
  a rejected Add); null for a confirmed order never placed and for a rejected Hold. The Decisions page
  reads that value from the API and no longer computes it.
- **Contestants.** *Ledger as proposed*: every confirmed or rejected proposal as if followed, signed by
  its action (Add/Hold keep the name, Trim/Exit hold the S&P 500). *Owner as decided*: the decision
  value above. A rejected proposal counts for both. *Paper picks* (one row per candidate source, User /
  Ledger / Scan): every opportunity candidate in any status, from its price-stamped `Created` event to a
  stamp at the same 30-day horizon (an `Expired` event or the daily horizon `Snapshot`, within 7 days of
  it); a pick with no stamp in that window is left unscored, never priced late. Expired and superseded
  proposals are listed, never scored.
- **Figures.** Per contestant, over its scored rows: mean, median, the share that beat the S&P 500 (excess
  > 0, never a win rate against zero) and the worst row, gross and net. Net runs each row through
  `ThesisPerformanceCalculator` with `ThesisTrackRecord:Friction`; for a proposal the friction falls on
  the side the decision chose (the S&P 500 for a reduction). It is a modelled after-cost figure, not gated
  on a verified cost basis like the track record's (#688), because a proposal as proposed has no fill.
- **Sample size.** Below `MinimumClosedSampleSize` (30) scored rows a contestant reads "too few to tell
  skill from luck (n of 30)". Windows overlap, so n counts decisions, never days. The weekly brief carries
  only Ledger-as-proposed's gross mean, to one decimal.
- **Coverage vs the S&P 500 ("our own index").** The `coverage` block grades the coverage universe from stored
  daily adjusted closes (`CoverageGrader`; no model call, nothing fetched). Each membership (an add to its
  removal or today; a re-added name counts again; a covered name with no journal add counts from its member
  row) is one equal-weight observation. Entry is the first bar on or after the add date, exit the last bar on
  or before the window end, each within 7 days; the S&P 500 is read on the same two dates. The window ends at
  the horizon (30 and 90 days; 90 is the headline) or at the removal if that came first, so a removed member
  keeps its graded history to the removal date (`throughRemoval`). List return and benchmark return are the
  means over graded memberships, excess is their difference in points, and the beat share is the share whose
  own excess > 0. A membership whose horizon (or closing bar) has not arrived is `awaiting`; one with no stored
  bar at entry or exit is `notPriced`. A horizon with no graded membership reads "not enough history yet" and
  carries no figures; below 30 graded memberships it reads "too few to tell skill from luck (n of 30)". Each
  horizon also grades every source on its own: the add reason (Held, Watchlist, Screen, Ledger, User) and,
  for a Screen add, the screen tag (the first screen-tag nomination reason of the newest candidate created by the add, else its first reason),
  and the add rule the coverage journal recorded (`held`, `watchlist`, `ledger_nomination`, `buy_twice_in_window`; null for a member with no journal add), so a Ledger nomination and a Ledger buy-twice are graded apart.
  The grade needs bars for every member, so Radar's universe sync ingests coverage members that are not held,
  watched or under a thesis (`UniverseKind.Coverage`).

### Book vs SPY (weekly brief "Book vs SPY", MCP `get_book_performance`)

- **Surfaces.** The same `BookPerformance` is served at `GET /api/v1/radar/book-performance` (every period).
  The Home dashboard's "Book vs S&P 500" card and the Accounts brokerage Performance panel show the same
  component (finance-framework P2), with rows for the model's two headline windows (finance model, ruled
  2026-11-15) and then one context row. Every row shows the two signed percentages `bookTwr` vs `spyTwr`. The
  TWR is computed on USD values, and a row shows no money amount, so nothing is converted to the base currency.
  A period counts as measured only when it has both TWRs, `delta`, `bookTwrFrom` and `bookTwrTo`, so both
  returns cover the same dates. No row ever stands in for another row's window, and no window shows twice:
  when two measured periods cover the same `bookTwrFrom` and `bookTwrTo`, one row shows it, in the order since
  inception, then 12 months, then 3 months. A 12-month row whose window since inception already shows is left
  out, not marked "Not measured yet".
  - **12 months** (the `1Y` period, rolling 12 months). It is shown from `bookTwrFrom`, with QQQ over the same
    dates when measured. While 1Y is not measured, the row reads "Not measured yet". For example, the
    brokerage history may be shorter than a year: `ComputeBookTwr` needs a close within 7 days of the period
    start. The row never falls back to a shorter period.
  - **Since inception.** It is read from its own period, `BookPerformancePeriod.SinceInception` (value 4, issue
    1575). It opens on the first snapshot close whose cash-inclusive brokerage total is above zero: earlier
    empty or unsplit days are not the book's start, because a return needs a base. It closes on the latest
    close, and `since` is that opening date. The figure is the same M3 chain as every other period (flows taken
    out, a provider's link day bridged, the same quality and reasons), against SPY's adjusted close between
    the same two dates, so `delta` is like for like. The edge allowance is trivially met at the opening, since
    the window is defined by it; the closing must still sit within the usual allowance of today. With no close
    that ever held value, or only one, the period is left out or carries no `bookTwr`, and the row reads
    "Not measured yet". Example: closes 10,000, 10,500, then 12,075 after a 1,000 deposit on the last day
    give 1.05 x (12,075 / 11,500) - 1 = 10.25%, against SPY 400 to 440 = +10%, so `delta` is +0.25 points. The
    window grows with the history, so it shows the same dates as 1Y once the book is exactly a year old.
    Snapshots older than a year are kept weekly (Retention), so beyond a year the opening is the newest kept
    close of the first valued week.
  - **3 months (context).** The `3M` period appears only when measured. It is context, not a headline window.
  Each headline row's badge is `bookTwrQuality`, the worst quality its `bookTwrReasons` imply
  (`HeadlineQualityMapper`), so the badge reads the same reasons the brief's "(est.)" does. A one-line basis
  note under the figures names the cash-inclusive time-weighted return against SPY's adjusted-close return over
  the same dates. The card renders nothing while none of the three windows is measured. The card also flags a
  book or sleeve row of the track-record rule window (`GET /api/v1/research/theses/track-record`) whose stored
  `sustainedUnderperformance` is set. The flag is read as stored, never recomputed, and is left off if the
  record cannot be read. No new calculation: every figure is the one above.

- **Income received (issue 1532).** `GET /api/v1/radar/book-performance/income` and the `income` field of
  `get_book_performance` read the brokerage book's income from rows already collected, as a view with no new
  source: `BrokerageCashTransaction` dividends, payments in lieu, broker and bond interest and the withholding
  tax rows, and `CryptoFlowEvent` rewards and airdrops (staking) priced at the event's `UnitPriceUsd`. Each
  amount is converted to USD on its own date. Windows are the trailing 12 months (the day one year ago excluded)
  and year to date; each carries `gross`, `withholding` and `net = gross - withholding`, and the tax is shown,
  never hidden inside the net. A reward with no USD price is counted in `unvaluedReceipts`, not valued at zero. A cash row converted without a
  published rate (today's rate, the seed table or 1:1 for an unknown currency, §3) stays in the totals and is counted
  in `approximateReceipts`, with its `FX_TODAY_RATE` / `FX_UNKNOWN_1TO1` code in `fxReasons`; a nearest-published
  rate is a published rate and is not counted.
  `forwardAnnualUsd` is a holding's stored `ValuationSnapshot.DividendYield` times its USD value, null without a
  yield; `yieldOnCost` is the trailing-12-month net over the verified cost basis (every row of the holding
  `Verified`), null otherwise. Book-level estimate and yield sum or divide only the holdings that supply the
  input. `nextExDividend` is the next `ex_dividend` event within 90 days. The figures are separate axes: no
  composite score and no total return.

- **Cost of investing (issue 1533).** `GET /api/v1/wealth/brokerage/costs` and `GET /api/v1/wealth/crypto/costs`
  (the cost row of each Holdings growth card) sum what a sleeve cost to run since 1 January, from rows already
  collected, as a view with no new source: `BrokerageTrade` commissions and taxes, `BrokerageCashTransaction` fee,
  commission, conversion-surcharge and withholding rows, and `CryptoTradeRecord` fees (`FeeUsd`). Each amount is
  converted to USD on its own date and reported by kind: `commissions`, `fees`, `fxConversion`, `withholding`,
  `total`. Flex books money paid as a negative amount, so a cost is the negation and a refund (an adjustment or a
  reversed tax) reduces it. **FX conversion cost** is only what is recorded: the commission on a currency-pair
  (`CASH`) trade and a broker's conversion surcharge; the spread inside the rate is not recorded and not
  estimated. Interest paid on margin is financing, not one of the four kinds, and is left out. A crypto fee with no
  `FeeUsd` is counted in `unvaluedRows`, not valued at zero; a cash row converted without a published rate stays in
  the totals and is counted in `approximateRows`, with its code in `fxReasons` (§3). `shareOfReturns` is
  `cost / (growth + cost)` over the growth window, because the sleeve growth (§8) is already after costs; costs
  dated before the window opens or after it closes (its last value-series point) are left out of it. It is null,
  never zero, when the growth is unknown or the return before costs is not positive. The controller applies the
  base currency like the growth card. The figures are separate axes: no composite score.

- **What the figure is (C2, decided 2026-10-15).** `bookTwr` is the brokerage sleeve's **time-weighted
  return** (finance-framework M3): the daily snapshot closes chained, each sub-period's return taken with the
  deposits and withdrawals the brokers report (§8 *Brokerage contributions vs growth*) taken out, so a
  contribution is not a gain. `spyTwr` is SPY's adjusted-close (total) return over the **same dates**
  (`bookTwrFrom` to `bookTwrTo`, the last bar on or before each, M9), so `delta` and the `outperform` /
  `underperform` verdict compare like with like. The brief labels it "Book TWR". The fictional example from
  before the fix: 10,000 grows to 11,000, a 10,000 deposit makes it 21,000, it ends at 19,800 - the old figure
  read +98%, this one reads +3.7%. The money-weighted split of the same sleeve is in the Accounts brokerage section (§8).
- **Cash-inclusive scope.** The TWR runs on `net_worth_snapshots.brokerage_total` (IBKR + Inzhur, idle
  broker cash included), not on `brokerage_invested`. A purchase from idle cash moves value inside the scope,
  so it is not a gain, and a deposit is a flow at the scope's edge, so it can be taken out. This deviates from
  the earlier "SPY holds no cash" choice deliberately: an invested-only series reads every purchase from cash
  as a gain with no flow to take out. Idle cash does dilute the book's return against SPY; that is a real
  allocation cost, not a measurement error. Crypto, banking and venue fiat are not in the series.
- **Window.** The closes inside the period, from the first one that holds value (a scope that held nothing
  has no base) to the latest. Both ends are held to the edge tolerance below; outside it, or with fewer than
  two closes, `bookTwr`, `delta` and `verdict` are null and `spyTwr` falls back to the first bar on or after
  the period's start (the brief shows `Book TWR N/A`).
- **Provider links are bridged, not read as return.** The day a provider was linked (its earliest active
  connection's `CreatedAt`, UTC) is seen by the close after it and maybe its own close (the snapshot runs at
  01:00 UTC), so the stretch from the last close before the link to the first close after it becomes one
  sub-period with a zero return whose whole change, less its recorded flows, is capital (`ScopeLinks`). A
  link on the window's first close moves the opening past it; on the last close it moves the closing before
  it. `bookTwrReasons` then carries `SCOPE_CHANGED` (informative: the measure handled it).
- **A close of zero is a failed read unless a withdrawal explains it.** A brokerage total of 0 after a valued
  close with no recorded withdrawal in between is dropped as a missing valuation, not chained as a total loss,
  and the figure carries `UNKNOWN_FLOW` (an estimate). So does value that appears from an empty scope with no
  recorded flow.
- **A provider with no deposits on record makes it an estimate.** While a linked provider has never reported
  a deposit or withdrawal (IBKR until the Flex Query includes *Deposits & Withdrawals* and the backfill runs),
  its contributions stay inside the chain as return. The figure is still shown, with `UNKNOWN_FLOW` naming the
  provider in `bookTwrReasons`, and the brief appends "(est.)". The other end-row flags (stale source,
  reconstructed row, FX status of the ends and of every flow's conversion) carry over the same way.
- **The invested value's change stays as `Book`.** Each period also carries `Book`, the plain change in
  invested value, as a typed headline record (finance-framework §3.6): `VALUE_CHANGE` over `START_VALUE` on
  scope `invested_brokerage`, deposits included - a separate figure, not the TWR. It reads
  `net_worth_snapshots.brokerage_invested`: a snapshot whose split is null is left out (never zero, never the
  cash-inclusive total), the window opens on the first split day at or after the period's start and closes on
  the latest split day, and both ends are held to the edge tolerance `clamp(round(periodDays × 0.1), 1, 7)`
  days (`periodDays` = today minus the period's start; 1W → 1, 1M → 3, 3M and 1Y → 7), the same tolerance the
  TWR window uses. Its `amount` is the dollar change and its `percent` the change in percentage points. With no
  measurable window it is UNAVAILABLE with `NO_SPLIT` when the period has snapshot days whose split was not
  measured, `SHORT_HISTORY` otherwise; a zero opening value keeps the dollar change and withholds the percent
  with `ZERO_BASE`, and so does a provider linked inside the window (`SCOPE_CHANGED`: the linked value would
  read as a change). The two end rows' brokerage source staleness, `IsApproximate` and `fx_status` become its
  quality and reasons.

- **Holdings-based return (the flow-neutral companion, R1(b)).** Each period also carries
  `holdingsBasedReturn` / `spyPriceReturn` / `holdingsBasedDelta`, labelled "holdings-based return" vs
  "S&P 500 price return". It reuses the `BookDrawdownCalculator` method (`HoldingsBasedReturnCalculator`):
  each step between two consecutive brokerage holdings captures (Risk's `holding_snapshots`, written by
  the daily risk check) revalues the quantities held at the **earlier** capture at the **later** capture's
  prices (price = USD value ÷ quantity), the ratio to the earlier value is the step's return, and the steps
  chain. A position that was not held at the earlier capture adds nothing to that step, so a deposit or a
  purchase from idle cash reads 0%, not a gain. Fictional example, the one above with no price change:
  1,000 + a 500 deposit that buys 5 more shares at an unchanged 100 reads +50% as a value change and 0% here.
  - **Price return, not total return.** Dividends paid to cash are outside the index, so the comparator is
    SPY's change in **close** (`DailyBar.Close`) between the first and last capture the index covers (the
    latest SPY bar at or before each capture's date), not the adjusted close the value-change comparison
    uses. The span can sit inside the period by up to the edge tolerance at each end; SPY is measured over
    that same span, not over the nominal period.
  - **Window.** The captures at or after the period's start, with the same edge tolerance as the book
    value-change figure (`clamp(round(periodDays × 0.1), 1, 7)` days at both ends).
  - **A reason, never 0.** `holdingsBasedUnavailableReason` is `InsufficientCaptures` (fewer than two
    captures in the window), `WindowNotCovered` (an end beyond the tolerance), `MissingPrice` (a position
    held at two consecutive captures has no value at one of them; `holdingsBasedMissingPriceSymbols` names
    it, and one such step withholds the whole window) or `NoInvestedBase` (no priced position to revalue).
  - **Splits and sales.** A position whose quantity moved more than 10% while its value moved less than 2%
    is a reorganisation and is carried flat for that step. A position sold between two captures is carried
    at its earlier value for that step (its exit price is not in a capture) and contributes nothing after:
    the sale step understates that position's move. The true TWR (dated external flows) is `bookTwr` above.
  - **Scope.** The brokerage sleeve of the holdings captures, which is invested positions only (broker
    cash is not a position); `bookTwr` above is the cash-inclusive figure.
  - **In the brief.** The same bullet carries `Holdings-based return X vs S&P 500 price return Y`, or
    `Holdings-based return N/A (<reason>)` when there is no number.

## 11. Projections: the twelve-month figure and FIRE (#433, M10)

Both projections run on one engine, `Projection` (`FinanceSentry.Core/Measures/Projection.cs`, M10), and read
their inputs through one reader, `ProjectionInputsReader` (Wealth module), so they share the assumption set,
the savings path and the starting net worth (decision C8; gap G7 closed). Computed on read; nothing is persisted.

- **Inputs.** The latest net-worth snapshot (§8) and the per-user monthly flow from
  `IHonestMonthlyFlowReader` (the counterparty- and transfer-corrected flows of §5/§5.1, USD per §3).
  Only COMPLETE months in the trailing six count (the in-progress month is dropped); fewer than 3, or no
  snapshot, gives `InsufficientHistory` and no projection.
- **Savings path** = the median of the complete months' `NetUsd`. Even-length samples average the two
  middle values. The response carries how many complete months it was taken over (`completeMonths`).
- **The assumption set** (`ProjectionAssumptions`) is per-user (`IUserFireAssumptionsReader`), defaulting
  to a 4% safe withdrawal rate and a 5% real annual return. Both the Settings form and `PUT /profile`
  (`UpdateProfileCommandValidator`, 400 when out of range) bound them to 0.5-10% and 0-15%.
- **The return is a range** (`realAnnualReturnRange`): low / central / high = the person's return − 3
  points / the return / + 3 points, the low bound floored at 0% real (and never above the central one).
  On the defaults that is 2% / 5% / 8%. The three-point spread is the UK FCA's (COBS 13 Annex 2 lower,
  intermediate and higher projection rates, 2% / 5% / 8%); the US standards the framework cites (FINRA
  2210(d)(1)(F) / 2214, the DOL lifetime income illustration) fix how a projection is disclosed, not its
  bounds. The withdrawal rate is a single value, not a range.
- **Compounding.** Every projection compounds the current balance and level monthly contributions at the
  real return converted to a monthly rate (`(1 + r)^(1/12) − 1`): after `n` months the value is
  `NW·(1 + rm)^n + c·((1 + rm)^n − 1) / rm`, or `NW + c·n` at a zero return. The return is real, so every
  projected figure is in today's money.
- **Disclosure.** Each projection states its assumptions in words next to it, with the range and
  "Hypothetical, not a guarantee." (`PROJECTION_DISCLOSURE` in `projection.utils.ts`; the FIRE brief ends
  with the same sentence).
- **Currency.** The handlers compute in USD; `WealthController` re-expresses the amounts in the profile base
  currency and returns `baseCurrency` (§3). Rates and month counts are not converted. The monthly brief
  reads the FIRE handler directly and stays USD.
- `HasStaleSleeves` is true on both when any of the latest snapshot's sources is stale (`STALE_SOURCE` on
  its per-source rows, or `StaleSleeves` on a snapshot taken before them, §8). Neither projection carries
  a headline record yet (finance-framework §3.6). Both tiles show a warning notice while it is set (the
  twelve-month line only while it shows a figure).

### Twelve-month projection (Breakdown)

`GET /wealth/projection` (`GetNetWorthProjectionQuery`) returns the net worth twelve months out
(`projectedNetWorth`: low / central / high) from the latest snapshot plus the savings path, compounded at
each of the three returns. A negative savings path still projects: the range shows the drawdown. The Breakdown page
reads "In 12 months: about $X ($low to $high)" with the assumptions line beneath it
(`fns-net-worth-projection`); `InsufficientHistory` renders nothing in the line's fixed slot. Before M10
this figure was computed in the browser as median monthly savings × 12 with no market return.

### FIRE projection

`GET /wealth/fire` (`GetFireProjectionQuery`, math in `Projection.FinancialIndependence`) projects the date
net worth reaches the financial-independence target.

- **Annual spend** = 12 × the median of the complete months' `OutflowUsd` (total honest outflow, the
  same figure the savings rate uses).
- **Target** = annual spend ÷ safe withdrawal rate. A non-positive rate is guarded to a zero target
  (reads as already reached).
- **Outcome.** Net worth ≥ target → `AlreadyReached`; else savings ≤ 0 → `NotSaving` (no date); else
  `Projected`. Months to target solve the compounding formula above for `n` at each of the three returns:
  `ln((target·rm + c) / (NW·rm + c)) / ln(1 + rm)`. A zero return, or a non-positive denominator (deeply
  negative net worth), falls back to `(target − NW) / c`. A date is today plus the months rounded up.
  `projectedDate` / `monthsToFire` are the central return's; `monthsToFireRange`, `earliestDate` (high
  return) and `latestDate` (low return) the range. The tile reads "About X from now: between <earliest>
  and <latest> at a 2% to 8% return", collapsing to the central figure when both ends fall in one month.
- **Monthly brief.** `FireBriefJob` (1st of the month, 09:00 UTC) reads this same projection per user and
  raises an Info alert with a 10-cell gauge (`NetWorth ÷ Target`, clamped to 0-100%) plus the same
  assumptions in words, the months range and the disclosure. `InsufficientHistory` sends nothing; the job
  reads the snapshot with no person in scope, so the reader uses the `…Unscoped…` snapshot read keyed on
  the user id.

### Monthly-income lens (Breakdown, P5)

`GET /wealth/income-lens` (`GetMonthlyIncomeLensQuery`, math in `IncomeLens.MonthlyIncome`) shows the latest
snapshot's net worth as the monthly income it could pay: net worth × the safe withdrawal rate ÷ 12, in today's
money. It reads `ProjectionInputsReader` like the two projections above, so the total and the rate are the
ones the FIRE target uses, and it is that target's inverse (a total at the target pays exactly the annual
spend). It needs no savings history: only the snapshot and the rate. The rate is single-valued in C8, so the
lens is one figure, not a range. No snapshot, or a zero or negative net worth, gives `NoNetWorth` and no
figure; the hero then renders nothing (the line holds no fixed slot). The hero reads "As income: about $X a
month" with "Your $Y net worth drawn at R% a year, the safe withdrawal rate your financial-independence target
uses. In today's money. Hypothetical, not a guarantee." beneath it (`fns-monthly-income-lens`), plus a
stale-data note while `hasStaleSleeves` is set. `WealthController` converts the net worth and the income to the
profile base currency (§3); the rate is not converted. No headline record yet (finance-framework §3.6).

## 12. Payday transfer (#1272)

A transfer-sizing figure, not a wealth measure: the EUR to send so a Monobank card's amount owed plus a fixed monthly
outflow is covered once converted to UAH at the bank (`PaydayTransferCalculator`, BankSync; `GET /api/v1/payday-transfer`,
shown on the flow-breakdown page as `fns-payday-transfer-tile`). It adds no measure to the finance framework.

- **Amount owed.** The sum, over the user's live Monobank credit accounts in UAH, of the stored `CurrentBalance`
  (positive = debt, §2), each floored at zero: a card in credit owes nothing and does not offset another. It is the
  figure the Monobank sync already stores; nothing is fetched for it.
- **Fixed monthly outflow.** A per-user setting (`payday_transfer_settings`, default 15,000 UAH), never hard-coded in
  the arithmetic. It is the user's figure, not derived from transactions.
- **Rate.** Monobank's public `/bank/currency`, pair EUR (978) to UAH (980), field `rateBuy`: the bank buys the EUR from
  the person, which is what the conversion inside Monobank uses. Not `rateSell`, not a mid-market rate. The answer is
  cached five minutes and the last answer is served when a refresh fails; the tile prints the rate with the bank's own
  publication time, so a stale rate is visible as such. With no rate at all the UAH side still shows and the EUR side is
  empty.
- **Arithmetic.** `total = owed + outflow` (UAH); `exact = round(total / rateBuy, 2)` (EUR, to cents first so a
  sub-cent remainder never bumps the suggestion a whole step); `suggested = ceil(exact / step) * step`;
  `cushion = suggested - exact`. The step is a per-user setting (default 50 EUR). The margin is the rounding step, not
  an add-on.
- **Out of scope.** Reminders, automatic transfers, other cards, and any Home placement.

## 13. Monthly estimates (Budgets, #1231)

The Budgets page is a set of per-line monthly estimates the app fills in from the person's own history; a typed
amount is only an override over one line. Nothing about the estimate is stored: it is computed on every read
(`BudgetEstimateService`, pure engine in `Budgets/Application/Estimates`), in USD.

- **Spend it reads.** The Spending bucket of the honest flow breakdown (`IMonthlyCategorySpendReader`, built over
  `FlowBreakdownService`), by month and line, so card payments, transfers, investing and routing never count and a
  household or family-support transfer is a line of its own (`HOUSEHOLD`, `FAMILY_SUPPORT`) instead of looking like
  an uncategorised transfer. Converted to USD once, at the reader.
- **Window.** The `Projection.LookbackMonths` (6) complete months before the month shown; a past month learns from
  the six before itself, the current or a future month from the six before the current one. Months before the
  person's first transaction are "no data", not zero. A line with no spend in a usable month counts that month as
  zero: a quiet month is information, a missing one is not.
- **Left out, not zero.** A month is skipped (never counted as 0) when (1) a coverage hole (section 9) of that person
  overlaps it, open holes included, or (2) it is on the optional exclusion list (`Budgets:Estimates:ExcludedMonths`,
  empty by default; it applies to every user of the deployment, so it is for a gap that hits all of them, never one
  person's). The Sep/Oct 2026 default that once sat there is gone: the owner's card gap is found per person from
  `coverage_holes`, and another user's Sep/Oct history is used. The page names the skipped months in plain words (a
  coverage-hole month says the bank link has a gap there; a configured month is "left out of these estimates", with no
  claim about where the spending went). The month being viewed is checked against the same holes: when one touches it
  the summary carries `spendIncomplete` and the page says its spend is only what reached the app, so a thin month is
  not read as a thrifty one.
- **Estimate.** The median of the usable months per line (`Projection.Median`). Below
  `Projection.MinCompleteMonths` (3) usable months nothing is suggested from history; the page says how many months it
  has. Lines with a zero median and no spend this month are hidden; a line with spend and no estimate shows as spend.
- **Commitments.** An active, monthly commitment (subscription or installment, converted to USD) sits on the line its
  latest charge landed in, so a mortgage paid as a household transfer is not counted twice. On a committed line
  (loans, rent and utilities, family support, household) the commitment total replaces the median for the current and
  future months, so a loan with one payment left is estimated at what is still charged; an installment past its end
  date drops out. A committed line whose commitments have all ended (a completed installment, a lapsed or
  potentially-cancelled rent or subscription, whatever end date it carries, or an active one past its end date) is
  suggested nothing, not the median, which still holds the payments that stopped; an active commitment that ends in
  the month shown still counts for it. Ended commitments are read through `IActiveCommitmentsReader.GetEndedCommitmentsAsync` and placed like active
  ones; a past month ignores them (it learns from its own history). A committed line that never had a commitment keeps
  the median. On any other line the commitment is a floor: the estimate never falls below what its commitments charge,
  and an ended one leaves its median alone.
- **Override.** A hand edit is a `budgets` row for one line (stored in the person's base currency, as before). It
  replaces the line's estimate and the screen keeps the suggestion beside it; "Reset to suggested" deletes the row.
  An override on a line with no history still stands.
- **Month end.** Expected month end per line = what was spent for a past month; the estimate for a future one; for
  the current month spent plus what is still due before day 7, then the larger of the estimate and the pace
  (spent / elapsed fraction) through day 21, never below spent; a committed line is never paced. The month's headline
  is the sum. Off-pace uses `BudgetPace` (day 7-21, ratio at least 1.15), the same constants the alert job uses.
- **Alerts.** `BudgetBreachDetectionJob` still alerts per line, but only for lines the person set by hand (an
  override is the opt-in), at 90% (near limit) and 100% (exceeded) of the effective amount and on pace (day 7-21). It adds one month-level
  `BudgetBreach` alert when expected month end is at least 1.15 times the month's total estimate within the pace
  window, only for a person who has overrides and enough history (so the total is not merely their hand-set amounts).
- **Drill-down.** `HOUSEHOLD` and `FAMILY_SUPPORT` are identified by counterparty role, not by a stored transaction
  category, so no ledger category filter matches their spend: their cards offer no "View transactions" and the title is
  plain text, and a breach alert on either opens the Budgets page (`AlertAppPath.ForBudgetBreach`) instead of a
  category filter.

## 14. Exchange-rate insight (Subscriptions, #1226)

What a rate move did to a plan billed in a currency the person does not report in: the payment is fixed in its own
currency, so only its cost in the base currency moves. A display insight over the plan list, not a wealth measure
(`GetFxImpactQueryHandler`, Subscriptions; `GET /api/v1/subscriptions/fx-impact`, shown on the Subscriptions page as
`fns-fx-impact-widget`). It adds no measure to the finance framework.

- **Which plans.** Active rows of any kind (installment, split payment, subscription) whose currency is not USD, not
  EUR and not the person's base currency (`IsForeign`). A plan with no published rate history is left out rather than
  priced from today's live table, and so is every plan when the base currency itself has none. An empty plan list is
  the widget's data gate: the widget and its settings toggle render only when it is non-empty.
- **Rates.** Only rates a feed published (`GetPublishedSeriesAsync`, nearest earlier day within 7 days for weekends
  and holidays; never the gap-filled series). Base units per plan-currency unit on a date is
  `usdPerUnit(plan currency) / usdPerUnit(base)`, with USD as 1; quotes are shown inverted, plan units per 1 base
  unit (UAH per EUR).
- **Signing date.** The user-set `StartDate` when there is one, else the first charge detection saw
  (`LastChargeDate` minus the payments counted, stepped by cadence), flagged `SigningDateIsObserved`: detection sees
  about 13 months, so for an older plan without a start date the baseline understates the move.
- **Figures, in the base currency.** One payment at the signing rate and at today's rate, with the percent change.
  Remaining payments (`RemainingPayments`; null for an open-ended plan) at today's rate against the signing rate, the
  difference being `RemainingSaving`. `PaidSaving` is, over the payments already made (months from `StartDate` to the
  last charge, else the charges counted), `payment * (signing rate - rate on that payment's date)`; a payment date with
  no published rate near it is skipped, so a gap understates the saving and never invents one.
- **Sign.** Savings are positive when the plan got cheaper in the base currency than at the signing rate and negative
  when dearer; the page words them as saved or extra cost. The aggregate line sums `PaidSaving` and `RemainingSaving`
  across plans; plans with no known remainder add nothing to `RemainingSaving` and `HasUnknownRemainder` says so.
- **Sparkline.** The quote monthly from the signing date to today, ending on the latest published rate.
- **Setting.** Whether the device shows the insight is a per-device preference (localStorage, on by default); it is
  not an account setting and the server never sees it.

## 15. Cashflow profile: burn, savings rate and runway (#454 S1)

How much a person spends in a typical month, what share of income they keep, and how many months of that spending
their cash covers. A computed, context-only read (`GetCashflowProfileQueryHandler`, Wealth;
`GET /api/v1/wealth/cashflow-profile`; MCP `get_cashflow_profile`; the Flow Breakdown card
`fns-cashflow-profile`). It stores nothing, takes no declared income and adds no entity: every input is one §11
already reads, through the same `ProjectionInputsReader`.

- **Window.** The complete months in the trailing six (`Projection.LookbackMonths`); the in-progress month is
  dropped, exactly as for the projections (§11). The response names the months it covers (`fromMonth`, `toMonth`)
  and how many (`completeMonths`). Fewer than three (`Projection.MinCompleteMonths`) gives `InsufficientHistory` with
  reason `INSUFFICIENT_MONTHS` and no figure.
- **Income** = a month's `NetUsd + OutflowUsd` (net is inflow less outflow, so this is the month's honest inflow:
  counterparty and transfer corrected, §5). `incomeMonthlyMedian` is the median over the window
  (`Projection.Median`).
- **Burn** = `burnMonthlyMedian`, the median of the months' honest `OutflowUsd`. It is the figure FIRE multiplies by
  twelve for its annual spend (§11), so the two cannot disagree.
- **Savings rate** is **pooled**: the sum of the months' `NetUsd` over the sum of their income, a fraction rounded to
  four decimals (0.25 is 25%). It is negative while spending exceeds income (dissaving). A **per-month ratio is never
  returned**, and there is no chart of it: the per-month savings-rate chart was removed after it read -500,000% in a
  month whose income was near zero (§7), and pooling is what keeps one thin month from doing that. When the pooled
  income is zero or negative there is no base, so the whole profile is withheld (`InsufficientHistory`, reason
  `NO_POSITIVE_INCOME`).
- **Runway** = the latest snapshot's `CashTotal` (§8: every source's cash, card debt netted in, idle broker cash,
  venue fiat) ÷ `burnMonthlyMedian`, in months, rounded to one decimal. It is a duration at typical spending, not a
  forecast, and it ignores income. It is null, with `runwayReason`, when: there is no snapshot (`NO_SNAPSHOT`); the
  snapshot has no cash split, so cash was never measured and is unknown rather than zero (`NO_CASH_SPLIT`); typical
  spending is zero (`NO_BURN`); or cash is zero or negative (`NO_CASH`, which also sets `status` to `NoCash`, the one
  state where history is fine but the runway has nothing to stand on; burn, income and the rate are still returned).
- **Committed share** (`committedShare`): the window's pooled committed outflow ÷ pooled outflow, from
  `HonestMonthlyFlow.CommittedOutflowUsd` (§5a). It is a floor, not a measure, because the committed-outflow policy
  under-counts (§5a coverage note, still below the 40% bar #538 set for charting the split), so the card does not show
  it; it is on the API and the MCP tool. Null when any month lacks the split or nothing was spent.
- **Stale sources.** `hasStaleSleeves` is the §11 flag: a source of the snapshot the runway reads was carried forward.
- **Currency.** The handler computes in USD; `WealthController` re-expresses `incomeMonthlyMedian` and
  `burnMonthlyMedian` in the profile base currency and returns `baseCurrency` (§3). The rate, months, runway and share
  are not converted. The MCP tool speaks USD, like its siblings.
- **Status.** `Shown`, `InsufficientHistory` or `NoCash`, serialized by name.
- **Context only.** Every response carries a `disclosure` ("Context for your own planning, never a trading signal or
  advice. Computed from past complete months; not a forecast.") and the MCP description says the same. There is no
  signal wording, no goal and no link to the IPS.
- **Not here.** No declared income, no contribution-plan comparison and no per-goal figure: those are other slices of
  #454. Burn here is total honest outflow; the committed / discretionary split is §5a's.

## 16. Goal progress (IPS goals, #454 S2)

How far each goal on the person's Investment Policy Statement is from its target, and whether the current savings path
gets there. A derived read over the projection inputs of §11, not a new measure: `GetGoalsProgressQueryHandler` (Wealth;
`GET /api/v1/wealth/goals`, MCP `get_goals_progress`, the `fns-goals-progress` card on the Breakdown page). Computed on
read; it stores nothing, adds no goal entity and needs no migration.

- **Where the goals come from.** The IPS (`InvestmentGoal`: label, `TargetAmountUsd`, `TargetDate`, free-text priority,
  plus the `ContributionPlan`) through `IGoalsReader` (`FinanceSentry.Core`), implemented inside Research over its own
  `GetIpsQuery` and read only through the port, so Wealth never references Research (the pattern of
  `IRiskToleranceReader`). The IPS stays the single home of the goals; they are edited through `save_ips` (an in-app
  editor would write a new IPS version). A person with no current IPS, or an IPS with no goals, gets `NoGoals` and the
  card's empty state.
- **What a goal is measured against: the whole net worth plus savings.** Every goal starts from the latest snapshot's
  `TotalNetWorth` (§8) and the savings path of §11 (median complete-month net). Nothing is earmarked per goal, so two
  goals each count the same money and **goals are not additive**; the response (`basis`) and the card say so.
- **Same engine, same assumptions.** `Projection.RequiredMonthlySaving` solves the future-value formula of §11 for the
  contribution, `Projection.ValueAfter` runs it forward; both use the person's `ProjectionAssumptions` and its low /
  central / high return range from `ProjectionInputsReader`. There is no second return assumption set.
- **Per goal.** `monthsLeft`: whole calendar months from today to `targetDate` (at least 1 while the date is still ahead;
  0 once it is today or past). `requiredMonthlySaving`: the level monthly saving that takes the current net worth to the
  target by then, as a range. A higher return needs less, so `low` is the saving at the highest return and `high` at the
  lowest; it is floored at zero (a balance that compounds to the target alone needs no saving). `projectedAtTargetDate`:
  where the current savings path lands by then, as the range of `ValueAfter`. `alreadyReached`: net worth is at or above
  the target now.
- **`onTrack`.** `OnTrack` when the central projection reaches the target by the date, otherwise `Behind`. A date that
  has passed gives `OnTrack` if net worth reached the target and `Behind` (reason `TARGET_DATE_PASSED`) if not, with
  nothing projected. `NoTargetDate` / `NoTargetAmount`: the IPS goal lacks that input (a missing or non-positive
  amount, or a date more than 1,200 months (100 years) out, reason `TARGET_DATE_TOO_FAR`, `monthsLeft` still stated and
  no required saving or projection worked out), so nothing is claimed. `InsufficientHistory`: no snapshot (`NO_SNAPSHOT`), or under three complete months so
  there is no savings path (`INSUFFICIENT_MONTHS`; the required saving is still stated, it needs only the snapshot).
  `Behind` is context, not an alarm: the card draws it as a warning, not an error, and nothing downstream acts on it.
- **Plan against actual.** The IPS `ContributionPlan` (an amount per free-text cadence) next to the measured savings
  path: `plannedMonthly` converts `weekly`, `biweekly`/`fortnightly`, `monthly`, `quarterly`, `semiannual`, `annual`
  (weeks counted as 52 a year); any other cadence leaves it null with reason `UNRECOGNIZED_CADENCE` and the plan shown as
  written. `actualMonthlySavings` is the savings path (the median complete-month **net**, which is what is left after
  all spending, not only what was invested) and `difference` is actual minus planned. It is a comparison of two
  different things on purpose and is worded as such ("your median net").
- **Currency.** The handler computes in USD (`TargetAmountUsd` is already USD); `WealthController` re-expresses the
  targets, required savings, projections, net worth and plan amounts in the profile base currency and returns
  `baseCurrency` (§3). Months, counts and the return range are not converted.
- **Disclosure and boundaries.** Every response carries "Hypothetical, not a guarantee." and says it is context for the
  person's own planning, never a trading signal or advice; the MCP description says the same. The card states its
  inputs in words (net worth, monthly saving and the months it is the median over, the return and its range).
  `hasStaleSleeves` is the §11 flag and shows the same warning. No headline record yet (finance-framework §3.6).

## 17. Disposal-tax context (CGT and exit tax, #454 S6)

"If you sold this position today, the Irish regime that would apply and a rough amount." A derived read over the
position ledger of §1, not a new measure: `DisposalTaxContextReader` / `DisposalTaxCalculator` (Research;
`position.disposalTax` on the asset dossier, MCP `get_disposal_tax_context`, the `fns-disposal-tax` `<details>` block
under the position card). Computed on read; it stores nothing and needs no migration.

- **Gates: withhold, never guess.** A figure is shown only when all hold; otherwise `status` is `withheld`, there are no
  figures, and `withheldReasons` lists the codes that failed. `PROVIDER_NOT_SUPPORTED`: the position is not held at IBKR
  (Inzhur and crypto are a follow-up). `PARTIAL_COVERAGE`: `PositionReturnCalculator` coverage is not `complete`, or the
  FIFO walk of the fills does not add up to the held quantity. `UNCLASSIFIED`: the instrument has no human-set
  classification (`OrdinaryShare` -> CGT, `OffshoreFund` -> exit tax; two instruments in one symbol that disagree count
  as unclassified). `BASIS_NOT_VERIFIED`: the book position's `BasisState` is not `Verified` (§1, fs-688).
  `FOUR_WEEK_RULE` (CGT only) and `DEEMED_DISPOSAL_PASSED` (exit tax only) are below.
- **First-in-first-out lots, not average cost.** The fills are walked oldest first: a buy opens a lot (quantity times
  price plus the commission paid, in the trade currency), a sell or gift consumes the oldest lots first. The §1 return
  decomposition uses average cost; Irish matching is not average cost, so its realized figure is never reused here.
- **Euro.** Irish tax is computed in euro: each lot's cost is converted at the USD rate of its purchase date (the
  historical series of §3, one series per currency) and then at the euro rate of that day; the proceeds are today's
  value in USD at today's euro rate, shared across lots by quantity. All amounts in the context are EUR
  (`currency`); there is no base-currency re-expression. If a historical rate is missing the day falls back to today's
  rate, as §1's decomposition does.
- **Rates.** A versioned table keyed by tax year (`IrishTaxReference`), each value cited to revenue.ie in the source and
  flagged re-check each tax year: 2026 CGT 33%, annual exemption EUR 1,270 (per individual per year, shared by all that
  year's disposals), exit tax 38% on a fund gain with an 8-year deemed disposal. A year with no row reads the latest
  earlier row and sets `ratesCarriedForward`; a rate announced for a later year is not entered until enacted (a cut of
  the exit-tax rate from 1 January 2027 was announced but not enacted when the 2026 row was written).
- **CGT (ordinary share).** Tax = 33% of the net gain across the lots (floored at zero). `estimatedTaxEur` is before the
  annual exemption; `taxAfterExemptionEur` subtracts the full exemption and so assumes this sale is the year's only
  disposal. Under Irish rules a sale within four weeks of a purchase of the same shares (before or after) is matched
  to that purchase instead of first-in-first-out; that matching is not modelled, so a position with any buy and any sell
  within 28 days of each other is withheld as `FOUR_WEEK_RULE`.
- **Exit tax (offshore fund / ETF).** Tax = the exit-tax rate times the sum of each lot's positive gain: a modelling
  choice, no loss relief across lots (check with an adviser). Each lot carries `deemedDisposalOn`, its purchase date plus
  8 years, and the context names the nearest one still ahead. A lot already past its 8th anniversary has had a deemed
  disposal whose value on the day is not ingested, so its cost base is unknown: the whole estimate is withheld as
  `DEEMED_DISPOSAL_PASSED`.
- **Not modelled.** Selling costs on the sale, tax already paid on an earlier deemed disposal, a partial sale, other
  disposals in the year, foreign tax credits, dividends. `method` says so.
- **Boundaries.** Context for the person's own planning, never advice or a tax return: every context carries the
  refer-to-Revenue/adviser line, and the MCP description says the same and tells the agent not to estimate tax itself for a
  withheld position. No tax identifier or tax profile is stored; the annual tax pack (#435) is out of scope.

## 18. Declared income (#454 S4)

What the person says they receive, next to what landed. Stored (`wealth.income_sources`, `IncomeSource`, Wealth;
`GET/POST /wealth/income-sources`, `PUT/DELETE /wealth/income-sources/{id}`, `POST .../{id}/retire`; Settings →
Money profile; MCP `get_income_profile`), unlike the computed reads before it. **It is context: a declared figure never
replaces the observed income (§15) in any projection, goal or runway.**

- **Fields.** `kind` (Salary, Side, Other), `label` and `amount` (both field-encrypted at rest), `currency`, `cadence`
  (Monthly, Weekly, Fortnightly, Annual, Irregular), `grossOrNet`, `startDate`, `endDate` (null while it continues).
  The amount is **per cadence, in the source's own currency**; the person types what the payslip or invoice says.
- **Monthly equivalent** = amount × (12 / 12 monthly, 52 / 12 weekly, 26 / 12 fortnightly, 1 / 12 annual), rounded to
  two decimals. An **irregular** source has none (null): a guess would pass as a fact. The DTO carries it in the
  source's currency; the MCP read converts it **once, at the read**, with `CurrencyConverter.ToUsd` and sums the USD.
- **Active** means `startDate <= today <= endDate` (a null end is open). A retired source (`endDate` set to today, or
  to its start date if it has not started, with `retired_at` recording when) stays listed as history and adds nothing
  to the declared total; one retired before its start date is never active, even on that start date. Editing a source
  restates its dates and clears `retired_at`.
- **`declaredMonthlyUsd`** = the sum of the active, non-irregular sources' USD monthly equivalents, with `declaredBasis`
  `Net`, `Gross` or `Mixed`. Null when there is nothing to sum.
- **Variance** against `observedMonthlyUsd` (the cashflow profile's `incomeMonthlyMedian`, §15): `Matches` when
  observed is within 10% of declared, otherwise `ObservedLower` / `ObservedHigher`. Resolved in this order:
  `NoDeclared` (no active source), `NoObserved` (the cashflow profile withheld its income), `NotComparable` (the
  declared total is not a pure **Net** figure: observed income is what landed after tax, so a gross or mixed
  declaration, or only irregular sources, is shown but not held against it), then the comparison. `DeclaredUnreadable`
  replaces all of them on a host that holds no encryption key.
- **No key on the MCP host.** The MCP host holds no encryption key (#613), so it cannot decrypt `label` or `amount`.
  There the read returns each source's plain columns only (kind, currency, cadence, basis, dates, active), no label,
  amount or monthly equivalent, and `DeclaredUnreadable`. The in-app agent runs the same tool in the API host and
  gets the full read. Decrypting on the MCP host would mean distributing the key to a second host, which is a separate decision.

## 19. Career timeline and scenario projection (#454 S5)

Dated life-money events the person enters ("a raise on a date", a bonus, a leave), and a **scenario**: the savings path of §11
with those events applied, shown **next to** the baseline and never replacing it. Stored (`wealth.career_events`,
`CareerEvent`, Wealth; `GET/POST /wealth/career-events`, `PUT/DELETE /wealth/career-events/{id}`, `POST .../{id}/retire`;
Settings → Money profile → Career timeline; MCP `get_career_timeline`, and the scenario in `get_goals_progress`). **A scenario
is one the person entered, not a forecast: every surface says so, and the baseline (the median of the complete months, §11) stays
the default figure everywhere.**

- **Fields.** `kind`, `date`, `endDate` (a leave only), `label`, `amount`, `currency`, `note`, `retired_at`. `label`, `amount`
  and `note` are field-encrypted at rest; kind, dates and currency stay readable so a host without the key can still count
  events. Every write is on the audit trail by field name (the context's interceptor). Not stored: payslips, a structured
  employer, tax identifiers.
  A `date` and a leave's `endDate` may each be at most 50 years ahead (`CareerEventLimits.MaxYearsAhead`; the validator and
  the dialog enforce it), so a stored end can never overflow the month arithmetic.
- **Kinds and signs.** `IncomeStep`: income changes from `date` on by a **signed monthly** amount (a raise positive, a cut
  negative, never zero). `OneOffIn` / `OneOffOut`: a single positive amount received / spent in the month of `date`. `Leave`:
  income falls by a **positive monthly** amount from `date` through `endDate`, inclusive. Amounts are in the event's own
  currency and converted to USD once, at the read (`ScenarioReader`, `CurrencyConverter.ToUsd`, §3).
- **What counts.** An event counts when it is **not retired** and dated **after today**, or is a **leave under way** (started on
  or before today, end date after today): it counts the whole months left to its end date (end date counted, at least one),
  from the first month on. Any other event dated today or earlier is part of the baseline's trailing complete months already (a
  raise that happened, a leave that is over), so counting it again would double it: it stays listed as history and adds nothing.
  A retired event never counts, and an edit un-retires it (it restates the event).
- **Every change is a change to the monthly saving.** Spending is assumed not to move with income and tax is not modelled: an
  income step of +500 raises the saving by 500. The person enters what changes what they can save.
- **Month placement.** An event lands in month index `m` = the whole calendar months from today to its date (`ScenarioPath`):
  an event ten days out is in the first month, one forty days out in the second. A step then applies to every month from `m` on, a
  one-off to month `m` only, a leave to its length in whole months from `m` (end date counted, at least one; a leave already under way starts at month 0 and runs for the whole months left to its end date: a three-month leave costs three monthly savings however the projection's months line up with the calendar). Contributions land at the end of
  their month, as the level monthly saving does, so the scenario value is exactly the baseline value plus the future value of
  the changes (`Projection.ValueAfter` with deltas; at a zero return the changes simply add up).
- **The scenario in each projection** (same assumption set, same low / central / high return range as the baseline, C8):
  - *Twelve-month net worth*: `scenario.projectedNetWorth` on the baseline's 12-month horizon.
  - *Financial independence*: a month-by-month walk (`Projection.FinancialIndependence` with deltas, at most 1,200 months, the
    crossing month interpolated, because a changing saving has no closed form) at each of the three returns. The result is
    `Projected` (months, date, earliest / latest), `AlreadyReached`, `NotSaving`, or `NotWithinHorizon` when the target is not
    reached in 100 years (no date is invented; the whole range is withheld if any of the three returns never gets there).
  - *Goals* (§16): per goal with months left and a savings path, `scenario.projectedAtTargetDate`, `scenario.onTrack`, and
    `scenario.requiredMonthlySaving` = the level monthly saving still needed **once the events' future value is counted**
    (`Projection.RequiredMonthlySaving` with deltas; zero when the events get there on their own). The goal's baseline fields are
    untouched.
  - No scenario block at all when no event counts. With no snapshot or under three complete months there is no baseline, so no
    scenario either.
- **No key on the MCP host.** The MCP host holds no encryption key (#613), so it cannot read `amount`. There `get_career_timeline`
  returns each event's plain columns only (`readable: false`; no label, amount or note; `counted` and `retired` still work), and
  the projections and goals carry `scenario.status: Unreadable` with **no figure** whenever an event would count. The in-app agent
  runs the tools in the API host and gets everything. Because the goals scenario is derived from the encrypted amounts,
  `get_goals_progress` is on the audit trail too (`[SensitiveProfile]`).
- **No principal.** The monthly FIRE brief job reads the FIRE handler with no principal, so `ScenarioReader` uses the repository's
  `…Unscoped…` reads keyed on the user id (the Owner filter would match nothing). The brief text is the baseline only.
- **Currency.** The handlers compute in USD; `WealthController` re-expresses the scenario's amounts in the profile base currency
  with the baseline's (§3). Months and dates are untouched.

## 20. Financial profile and capacity indicator (#454 S7)

One agent-readable map of what is on file about the person, and a **suggested** band for the quarterly risk re-measurement.
Computed on read from the readers behind §15, §16, §17, §18 and §19; nothing is stored (`GetFinancialProfileQueryHandler`; MCP
`get_financial_profile`, and the indicator again in `record_risk_remeasurement`'s response). Every figure is context for the
person's own planning, never a trading signal: nothing here produces a buy, sell or hold call.

- **Sections and data quality.** `cashflow` (§15), `goals` (§16), `income` (§18), `career` (§19), `disposalTax` (§17 across the held
  positions), `taxProfile` (§21) and `risk` (the current IPS's risk fields), each `{dataQuality, reasons, data}` with `asOf` on the whole.
  `Complete`: everything the section is meant to say is present. `Partial`: some is, and `reasons` names what is not. `Missing`:
  nothing usable (`missingSections` lists them), so the reader states what it does not know instead of guessing. A section whose
  read throws is `Missing` with `SECTION_UNAVAILABLE`; the rest still returns. Rules: cashflow is `Missing` under three
  complete months, `Partial` with no runway or stale sources; goals `Missing` with no goals, `Partial` when a goal lacks a target
  or date or has no history; income `Missing` with nothing declared, `Partial` when the declared figure is unreadable, not
  comparable or has no observed income to meet; career `Missing` with no events, `Partial` when unreadable; disposal tax `Missing`
  with no positions or all withheld, `Partial` when some are withheld; tax profile `Missing` with nothing stated
  (`NO_TAX_PROFILE`), `Partial` with no jurisdiction (`TAX_JURISDICTION_NOT_SET`) or notes or a caveat unreadable on this host (`TAX_PROFILE_UNREADABLE`); risk `Missing` with no IPS, `Partial` with capacity or
  drawdown unset or a re-measurement due. **Missing is not zero**: a person with no declared income has not told us their income.
- **Summaries, not copies.** The income and career sections carry counts and the declared and observed monthly figures, never a
  source's or event's label, amount or note; the goals section carries each goal's standing without the return ranges (§16 has
  those). The disposal-tax section adds the shown positions' estimates **before the CGT annual exemption** (the year's disposals
  share it), in EUR, and counts the withheld positions by their typed reason; a venue holding is counted without reading its fills.
- **No key on the MCP host.** The MCP host holds no encryption key (§18, §19), so there the income and career sections are
  `Partial` (`DECLARED_UNREADABLE`, `CAREER_UNREADABLE`) and an unreadable declared income is **not** read as "no income". The
  in-app agent runs the tool in the API host and gets the full read.
- **Audit.** The tool aggregates declared profile data, so it is `[SensitiveProfile]`: every call, from an MCP client or the in-app
  agent, is on the audit trail by tool name and field names (never values). `record_risk_remeasurement` is marked too, because its
  response carries the indicator.
- **The capacity indicator** (`CapacityIndicator.Suggest`, a pure function in `Core/Measures`). Capacity is what the person can afford
  to lose; tolerance, what they would sit through, is never inferred. Each input **caps** the band the answer can reach, and the
  suggestion is the lowest cap, so one weak input holds it down however strong the others are:

  | Input | Cap |
  |---|---|
  | Runway (latest cash ÷ burn, §15; no cash is 0 months) | below 3 months: 1; below 6: 2; below 12: 3; below 24: 4; otherwise 5 |
  | Spending ÷ income in the typical complete month | at or above 1.0: 2 |
  | Income steadiness: (largest - smallest) ÷ median of the complete months' income | above 0.5: 4; above 1.0: 3 |
  | Observed income below declared income (§18 `ObservedLower`) | 4 |
  | Months to the nearest dated goal still ahead (§16) | below 12: 2; below 36: 3; below 60: 4 |

  The runway is the one input every suggestion stands on: without it the status is `Insufficient`, no band is suggested and
  `RUNWAY_UNKNOWN` is named. Any other input that is not known is left out of the answer and listed in `missing`, never filled in.
  The response lists every input read (`factors`: code, value, the highest band it allows, a plain-words note) and the capacity on
  the IPS today (`recordedCapacity`) with `differsFromRecorded`. It is a rubric, not a measurement: the thresholds are named
  constants on `CapacityIndicator` and are judgement, not a standard. **It never writes the IPS**: the owner says the number and
  records it with `record_risk_remeasurement`, which stores exactly what was passed; the suggestion is read before that write and
  is shown beside it.

## 21. Stated tax profile (#454)

What the person says about their own tax situation, kept as context for the agent to surface and refer. **Nothing is computed from
it**: the disposal-tax estimate (§17) comes from `FrictionConfig` and does not read it, and no figure anywhere applies a rate,
band or exemption because the profile says so. It is never tax advice: a response that carries it carries the disclosure
(`TaxProfileText.Disclosure`), and the agent refers the person to a qualified tax adviser for anything definitive.

- **Shape.** One row per person (`tax_profiles`, `TaxProfile`): `jurisdiction` (a two-letter country code, upper-cased; `IE` for
  Ireland), `jurisdictionNotes` and `caveat` (free text, at most 2,000 characters each). Every value is optional and a blank one is
  stored as **null, never as an empty string or zero**; a person who has set nothing has no row, and a read returns the empty
  profile (`updatedAt` null). Not stored: tax identifiers (PPSN), returns, correspondence.
- **Encrypted and audited.** `jurisdictionNotes` and `caveat` are field-encrypted (AES-256-GCM, the credential encryption service)
  and rotated with the other Wealth columns; the code stays readable so a host without the key can say which jurisdiction is on
  file. Every save is put on the audit trail by field name, never value (`tax_profile`); a read through MCP or the in-app agent is
  audited by the `get_financial_profile` mark (`Jurisdiction`, `JurisdictionNotes`, `Caveat`). The data download carries the
  decrypted profile and account closure erases it.
- **REST.** `GET /api/v1/wealth/tax-profile` (empty until set), `PUT` (restates the whole profile; an omitted field is cleared;
  at least one value is required) and `DELETE` (idempotent). All require sign-in; the Owner filter scopes them to the caller.
- **In the profile (§20).** The `taxProfile` section: `Missing` (`NO_TAX_PROFILE`) with nothing stated; `Partial` with no
  jurisdiction (`TAX_JURISDICTION_NOT_SET`) or with notes or a caveat that exist but are unreadable on this host
  (`TAX_PROFILE_UNREADABLE`; a keyless host with only a jurisdiction stated hides no text and stays `Complete`); otherwise
  `Complete`. On the MCP host, which holds no encryption key, the notes and caveat are null while `hasJurisdictionNotes` and
  `hasCaveat` still say whether they exist - the same rule as §18 and §19. **Unreadable is not "no profile".**
