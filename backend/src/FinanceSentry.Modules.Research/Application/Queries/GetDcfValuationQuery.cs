namespace FinanceSentry.Modules.Research.Application.Queries;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Core.Measures;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Application.Services.Fundamentals;
using FinanceSentry.Modules.Research.Domain.Fundamentals;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FinanceSentry.Modules.Research.Domain.Valuation;
using Microsoft.Extensions.Options;

/// <summary>
/// Discounted-cash-flow valuation for one equity ticker (#1269): a five-year unlevered free-cash-flow model, WACC
/// from CAPM and the market-value weights, a Gordon terminal value, two 5 x 5 sensitivity grids, the revenue growth
/// the current price implies, and an exit-multiple cross-check from <c>get_comps_valuation</c>. The optional
/// overrides (fractions: 0.08 = 8%) replace year-1 growth, operating margin, WACC, terminal growth and the
/// projection length for this call; the result echoes what it actually used. Computed on read from Yahoo; no LLM,
/// no stored row, no zero-filled gap.
/// </summary>
public record GetDcfValuationQuery(
    string Ticker,
    decimal? Growth = null,
    decimal? OperatingMargin = null,
    decimal? Wacc = null,
    decimal? TerminalGrowth = null,
    int? Years = null) : IQuery<DcfValuationResult>;

public class GetDcfValuationQueryHandler(
    IValuationDataService valuation,
    IFundamentalsService fundamentals,
    IDcfInputsSource inputs,
    IMarketDataService marketData,
    IQueryHandler<GetCompsValuationQuery, CompsValuationResult> comps,
    IOptions<ValuationOptions> options,
    TimeProvider clock,
    IAdjustedCloseReader closes) : IQueryHandler<GetDcfValuationQuery, DcfValuationResult>
{
    private const string TreasuryYieldSymbol = "^TNX";
    private const string TimeseriesSource = "yahoo:fundamentals-timeseries";
    private const string QuoteSummarySource = "yahoo:quoteSummary";
    private const string TreasurySource = "yahoo:^TNX";
    private const string SecSource = "sec-edgar:xbrl";
    private const string StoredBarsSource = "radar:daily-bars";
    private const string BenchmarkTicker = "SPY";

    // Yahoo's beta is five years of monthly returns; a measured one needs the three years GIPS asks of any
    // three-year figure, so it never rests on a short or gappy history.
    private const int BetaWindowYears = 5;
    private const int SecFactsPerConcept = 20;

    private const decimal PercentScale = 100m;
    private const int MoneyDecimals = 2;
    private const int RateDecimals = 4;
    private const int PercentDecimals = 1;
    private const int MultipleDecimals = 2;

    private const int HistoryPeriods = 5;
    private const int AveragingYears = 3;
    private const int GridHalfWidth = 2;
    private const decimal WaccStep = 0.005m;
    private const decimal TerminalGrowthStep = 0.005m;
    private const decimal GrowthStep = 0.01m;
    private const decimal MarginStep = 0.01m;
    private const decimal SolveLowGrowth = -0.30m;
    private const decimal SolveHighGrowth = 0.60m;
    private const decimal MaxPlausibleYieldPercent = 25m;
    private const double DaysPerYear = 365.25;

    // The ranges an override must sit in: they catch "8" sent for 8% as well as a typo.
    private const decimal MinGrowthOverride = -0.5m;
    private const decimal MaxGrowthOverride = 1m;
    private const decimal MaxMarginOverride = 1m;
    private const decimal MinWaccOverride = 0.01m;
    private const decimal MaxWaccOverride = 0.5m;
    private const decimal MinTerminalGrowthOverride = -0.05m;
    private const decimal MaxTerminalGrowthOverride = 0.1m;

    private readonly ValuationOptions settings = options.Value;

    // What the history says: the operating drivers, the revenue CAGR and the latest period's equity-accounted investments.
    private sealed record Derived(DcfMath.Drivers Drivers, decimal Cagr, decimal? EquityInvestments);

    private readonly record struct Failure(string Reason, string Detail);

    public async Task<DcfValuationResult> Handle(GetDcfValuationQuery query, CancellationToken ct)
    {
        var ticker = query.Ticker.Trim().ToUpperInvariant();
        var now = clock.GetUtcNow();

        if (InvalidOverride(query) is { } invalid)
        {
            return DcfValuationResult.NotEvaluable(ticker, null, null, DcfReasons.InvalidOverride, invalid, now);
        }

        var current = await valuation.GetCurrentMetricsAsync(ticker, ct);
        if (current is null)
        {
            return DcfValuationResult.NotEvaluable(ticker, null, null, DcfReasons.DataUnavailable, "no quoteSummary for the ticker", now);
        }

        if (current.NotApplicable)
        {
            return DcfValuationResult.ForNonEquity(ticker, now);
        }

        DcfValuationResult NotEvaluable(string reason, string? detail, IReadOnlyList<string>? caveats)
            => DcfValuationResult.NotEvaluable(ticker, current.Name, current.Currency, reason, detail, now, caveats);

        if (ValuationSectors.IsFinancial(current.Industry))
        {
            return NotEvaluable(DcfReasons.FinancialSector, "free cash flow is not meaningful for banks and insurers", null);
        }

        var coverage = (await fundamentals.GetFundamentalsAsync(ticker, 1, ct)).Coverage;
        if (coverage.Status != FundamentalsCoverageStatus.Covered)
        {
            return NotEvaluable(coverage.Status, coverage.Reason, null);
        }

        if (current.Price is not > 0m)
        {
            return NotEvaluable(DcfReasons.PriceUnavailable, "no current price", null);
        }

        var history = await inputs.GetAsync(ticker, ct);
        if (history is null)
        {
            return NotEvaluable(DcfReasons.DataUnavailable, "no statement history", null);
        }

        var flags = new List<string>();
        if (query.Growth is not null || query.OperatingMargin is not null || query.Wacc is not null
            || query.TerminalGrowth is not null || query.Years is not null)
        {
            flags.Add(DcfFlags.OverridesApplied);
        }

        var (derived, failure) = Derive(history, flags);
        if (derived is null || failure is { })
        {
            return NotEvaluable(failure?.Reason ?? DcfReasons.DataUnavailable, failure?.Detail, flags);
        }

        if (history.Currency is not { } statementCurrency)
        {
            flags.Add(DcfFlags.FxUnknown);
            return NotEvaluable(DcfReasons.EquityBridgeUnavailable, "the statements do not name one currency for every period", flags);
        }

        var bridge = ValuationBridge.Resolve(current, flags, statementCurrency);
        var sources = new List<string> { TimeseriesSource, QuoteSummarySource };
        if (bridge.NetDebt is null)
        {
            bridge = await FillDebtAndCashFromSecAsync(ticker, bridge, statementCurrency, flags, sources, ct);
        }

        if (bridge.NetDebt is not { } netDebt || bridge.ToQuotedUnit is not { } toQuoted)
        {
            return NotEvaluable(DcfReasons.EquityBridgeUnavailable, "net debt, or a currency conversion it needs, is missing", flags);
        }

        if (bridge.Shares is not { } shares)
        {
            return NotEvaluable(DcfReasons.SharesUnavailable, "no market capitalisation to count every share class in units of the quoted listing", flags);
        }

        var price = current.Price.Value;
        var drivers = derived.Drivers;
        var margin = query.OperatingMargin ?? drivers.OperatingMargin;
        drivers = drivers with { OperatingMargin = margin };
        var years = query.Years ?? settings.ProjectionYears;

        var riskFree = await RiskFreeAsync(ct);
        if (riskFree is not null)
        {
            sources.Add(TreasurySource);
        }

        var wacc = query.Wacc;
        var beta = current.Beta;
        if (wacc is null)
        {
            if (beta is null && riskFree is not null)
            {
                beta = await MeasureBetaAsync(ticker, flags, sources, ct);
            }

            if (riskFree is null || beta is null)
            {
                return NotEvaluable(
                    riskFree is null ? DcfReasons.RiskFreeUnavailable : DcfReasons.BetaUnavailable,
                    "WACC needs the 10-year Treasury yield and the beta; pass a wacc override to proceed without them",
                    flags);
            }

            wacc = BuildWacc(riskFree.Value, beta.Value, derived.Drivers.TaxRate, netDebt, bridge.Debt, shares * price / toQuoted, history, flags);
            if (wacc < MinWaccOverride)
            {
                wacc = MinWaccOverride;
                flags.Add(DcfFlags.WaccFloored);
            }
        }

        var terminalGrowth = query.TerminalGrowth ?? CappedTerminalGrowth(riskFree, wacc.Value, flags);
        var firstYearGrowth = query.Growth ?? CappedGrowth(derived.Cagr, flags);

        DcfMath.Scenario BuildScenario(decimal growth, decimal operatingMargin, decimal discountRate, decimal terminal) => new(
            drivers with { OperatingMargin = operatingMargin },
            DcfMath.FadingGrowthPath(growth, terminal, years),
            discountRate,
            terminal);

        decimal? PerShare(DcfMath.Scenario scenario)
            => DcfMath.Value(scenario) is { } v
                ? CompsMath.PerShareFromEnterpriseValue(v.EnterpriseValue, netDebt, shares) * toQuoted
                : null;

        var baseScenario = BuildScenario(firstYearGrowth, margin, wacc.Value, terminalGrowth);
        var valuationResult = DcfMath.Value(baseScenario);
        if (valuationResult is null)
        {
            return NotEvaluable(
                DcfReasons.TerminalGrowthNotBelowWacc,
                $"terminal growth {terminalGrowth:P2} is not below WACC {wacc.Value:P2}: the Gordon terminal value has no finite value",
                flags);
        }

        if (PerShare(baseScenario) is not { } valuePerShare)
        {
            return NotEvaluable(DcfReasons.NegativeEquityValue, "the equity value after net debt is not positive", flags);
        }

        if (valuationResult.TerminalShare > settings.TerminalHeavyShare)
        {
            flags.Add(DcfFlags.TerminalHeavy);
        }

        if (DepreciationAboveCapex(drivers))
        {
            flags.Add(DcfFlags.DepreciationAboveCapex);
        }

        // Free cash flow starts at operating income, which leaves out the income of joint ventures and associates, and
        // the bridge subtracts only net debt, so their value is in neither (December 2026: Eni held 13.2 billion euros
        // of them at book, a fifth of its market value).
        if (derived.EquityInvestments is { } investments && investments > 0m
            && investments >= settings.EquityInvestmentsMaterialShare * (valuationResult.EnterpriseValue - netDebt))
        {
            flags.Add(DcfFlags.EquityInvestmentsOmitted);
        }

        var waccByGrowth = BuildGrid(
            "wacc", "terminalGrowth",
            DcfMath.Axis(wacc.Value, WaccStep, GridHalfWidth),
            DcfMath.Axis(terminalGrowth, TerminalGrowthStep, GridHalfWidth),
            (w, g) => PerShare(BuildScenario(firstYearGrowth, margin, w, g)));
        var growthByMargin = BuildGrid(
            "year1Growth", "operatingMargin",
            DcfMath.Axis(firstYearGrowth, GrowthStep, GridHalfWidth),
            DcfMath.Axis(margin, MarginStep, GridHalfWidth),
            (g, m) => PerShare(BuildScenario(g, m, wacc.Value, terminalGrowth)));

        var waccGridValues = waccByGrowth.Values.SelectMany(row => row).OfType<decimal>().ToList();

        var implied = DcfMath.Solve(
            g => PerShare(baseScenario with { GrowthPath = DcfMath.ConstantGrowthPath(g, years) }),
            price,
            SolveLowGrowth,
            SolveHighGrowth);
        if (implied is null)
        {
            flags.Add(DcfFlags.ImpliedGrowthOutOfRange);
        }

        var crossCheck = await ExitMultipleAsync(baseScenario, netDebt, shares, toQuoted, flags, sources, ticker, ct);

        var summary = new DcfSummary(
            Money(valuePerShare),
            price,
            Math.Round((valuePerShare / price - 1m) * PercentScale, PercentDecimals),
            waccGridValues.Count > 0 ? Money(waccGridValues.Min()) : null,
            waccGridValues.Count > 0 ? Money(waccGridValues.Max()) : null,
            implied is { } g1 ? Math.Round(g1 * PercentScale, PercentDecimals) : null,
            Math.Round(derived.Cagr * PercentScale, PercentDecimals),
            Math.Round(valuationResult.TerminalShare * PercentScale, PercentDecimals));

        var assumptions = new DcfAssumptions(
            Math.Round(wacc.Value, RateDecimals),
            Math.Round(terminalGrowth, RateDecimals),
            riskFree is { } rf ? Math.Round(rf, RateDecimals) : null,
            beta,
            settings.EquityRiskPremium,
            Math.Round(drivers.TaxRate, RateDecimals),
            years,
            baseScenario.GrowthPath.Select(g => Math.Round(g, RateDecimals)).ToList(),
            Math.Round(margin, RateDecimals),
            Math.Round(drivers.DepreciationPct, RateDecimals),
            Math.Round(drivers.CapexPct, RateDecimals),
            Math.Round(drivers.NwcPctOfRevenueChange, RateDecimals),
            Math.Round(drivers.BaseRevenue, 0));

        return new DcfValuationResult(
            ticker,
            NotApplicable: false,
            current.Name,
            current.Currency,
            NotEvaluableReason: null,
            Detail: null,
            summary,
            assumptions,
            new DcfSensitivity(waccByGrowth, growthByMargin),
            crossCheck,
            flags.Distinct().ToList(),
            sources.Distinct().ToList(),
            now);
    }

    // --- overrides ---

    private static string? InvalidOverride(GetDcfValuationQuery q)
    {
        if (q.Growth is { } g && g is < MinGrowthOverride or > MaxGrowthOverride)
        {
            return $"growth must be a fraction between {MinGrowthOverride} and {MaxGrowthOverride} (0.08 = 8%), got {g}";
        }

        if (q.OperatingMargin is { } m && m is <= 0m or > MaxMarginOverride)
        {
            return $"operatingMargin must be a fraction above 0 and at most {MaxMarginOverride} (0.20 = 20%), got {m}";
        }

        if (q.Wacc is { } w && w is < MinWaccOverride or > MaxWaccOverride)
        {
            return $"wacc must be a fraction between {MinWaccOverride} and {MaxWaccOverride} (0.09 = 9%), got {w}";
        }

        if (q.TerminalGrowth is { } t && t is < MinTerminalGrowthOverride or > MaxTerminalGrowthOverride)
        {
            return $"terminalGrowth must be a fraction between {MinTerminalGrowthOverride} and {MaxTerminalGrowthOverride} (0.025 = 2.5%), got {t}";
        }

        if (q.Years is { } y && y is < ValuationOptions.MinProjectionYears or > ValuationOptions.MaxProjectionYears)
        {
            return $"years must be between {ValuationOptions.MinProjectionYears} and {ValuationOptions.MaxProjectionYears}, got {y}";
        }

        return null;
    }

    // --- history -> drivers ---

    private (Derived? Value, Failure? Failure) Derive(DcfInputs inputs, List<string> flags)
    {
        var periods = inputs.Annual
            .Where(p => p.Revenue is > 0m && p.OperatingIncome is not null)
            .Take(HistoryPeriods)
            .ToList();
        if (periods.Count < AveragingYears)
        {
            return (null, new Failure(
                DcfReasons.InsufficientHistory,
                $"{periods.Count} annual periods with revenue and operating income; {AveragingYears} are needed"));
        }

        var latest = periods[0];
        var window = periods.Take(AveragingYears).ToList();
        var margin = window.Average(p => p.OperatingIncome!.Value / p.Revenue!.Value);
        if (latest.OperatingIncome <= 0m || margin <= 0m)
        {
            return (null, new Failure(DcfReasons.NoOperatingProfit, "the latest annual operating income or the 3-year average margin is not positive"));
        }

        var depreciation = Mean(window, p => Ratio(p.DepreciationAndAmortization, p.Revenue));
        var capex = Mean(window, p => Ratio(p.CapitalExpenditure, p.Revenue));
        if (capex is null && Mean(periods.Skip(AveragingYears), p => Ratio(p.CapitalExpenditure, p.Revenue), first: true) is { } earlier)
        {
            capex = earlier;
            flags.Add(DcfFlags.CapexFromEarlierYear);
        }

        if (depreciation is null || capex is null)
        {
            return (null, new Failure(DcfReasons.CashFlowUnavailable, "depreciation and amortization or capital expenditure is missing"));
        }

        var annualRevenue = latest.Revenue!.Value;
        var baseRevenue = annualRevenue;
        if (inputs.TtmRevenue is { } ttm && inputs.LatestQuarterEnd is { } quarterEnd
            && quarterEnd.DayNumber - latest.PeriodEnd.DayNumber >= settings.TtmMinGapDays)
        {
            baseRevenue = ttm;
            flags.Add(DcfFlags.BaseYearTtm);

            // Every projected year and the terminal value grow from this base, while the margin and the ratios are
            // annual averages, so a base far from the latest full year carries that jump into the value (December
            // 2026: BP's last four quarters ran 25% above its 2025 revenue after an oil price rise).
            if (Math.Abs(ttm / annualRevenue - 1m) > settings.BaseYearFarFromAnnualShare)
            {
                flags.Add(DcfFlags.BaseYearFarFromAnnual);
            }
        }

        var drivers = new DcfMath.Drivers(
            baseRevenue,
            margin,
            EffectiveTaxRate(periods, flags),
            Math.Abs(depreciation.Value),
            Math.Abs(capex.Value),
            WorkingCapitalRatio(periods, flags));

        var oldest = periods[^1];
        var spanYears = (decimal)((latest.PeriodEnd.DayNumber - oldest.PeriodEnd.DayNumber) / DaysPerYear);
        var cagr = (decimal)(Math.Pow((double)(latest.Revenue.Value / oldest.Revenue!.Value), 1d / (double)spanYears) - 1d);

        // Year-1 growth starts at this CAGR while the free cash flow pays for no acquisition, so revenue a filer bought
        // is projected as growth that comes free (December 2026: Harbour Energy's 23.2% from 2022 to 2025 spans its
        // 2024 purchase of Wintershall Dea's fields, paid in cash and new shares; its revenue per share grew about 4% a year).
        if (AcquiredGrowth.InWindow(periods, settings))
        {
            flags.Add(DcfFlags.GrowthIncludesAcquisitions);
        }

        return (new Derived(drivers, cagr, latest.EquityInvestments), null);
    }

    private static decimal? Ratio(decimal? amount, decimal? revenue)
        => amount is { } a && revenue is > 0m ? a / revenue.Value : null;

    // With first: the newest year that has the ratio alone, not an average over the years that do.
    private static decimal? Mean(IEnumerable<DcfAnnualPeriod> periods, Func<DcfAnnualPeriod, decimal?> ratio, bool first = false)
    {
        var values = periods.Select(ratio).OfType<decimal>().ToList();
        return values.Count == 0 ? null : first ? values[0] : values.Average();
    }

    // Tax provision over pretax income, summed over the history: one loss-making year does not skew it. A rate above
    // the high-rate threshold is either a heavy tax regime or write-offs that cut pretax income but not the tax charge,
    // so it is measured again on pretax income before unusual items (flag TAX_RATE_BEFORE_UNUSUAL_ITEMS). December
    // 2026: BP's 68% falls to 37%, close to the 36% of operating income it pays in tax, while Equinor keeps 69% under
    // Norway's 78% petroleum tax. Below the threshold the rate stays on pretax income as reported: most filers'
    // unusual charges are deductible, so leaving them out of income but not out of the tax would understate the rate
    // (American Airlines' 28% would read 16%). A year the provider names no unusual items for keeps its pretax income
    // as reported. A rate still above the maximum is cut to it (flag TAX_RATE_CAPPED), never replaced by the lower
    // default; missing, or below 0, falls back to the default rate (flag TAX_RATE_DEFAULTED).
    private decimal EffectiveTaxRate(IReadOnlyList<DcfAnnualPeriod> periods, List<string> flags)
    {
        var rate = SummedTaxRate(periods, p => p.PretaxIncome);
        if (rate > settings.HighTaxRate)
        {
            flags.Add(DcfFlags.TaxRateBeforeUnusualItems);
            rate = SummedTaxRate(periods, p => p.PretaxIncome - (p.UnusualItems ?? 0m));
        }

        if (rate > settings.MaxTaxRate)
        {
            flags.Add(DcfFlags.TaxRateCapped);
            return settings.MaxTaxRate;
        }

        if (rate >= 0m)
        {
            return rate.Value;
        }

        flags.Add(DcfFlags.TaxRateDefaulted);
        return settings.DefaultTaxRate;
    }

    private static decimal? SummedTaxRate(IReadOnlyList<DcfAnnualPeriod> periods, Func<DcfAnnualPeriod, decimal?> income)
    {
        var profitable = periods
            .Select(p => (Tax: p.TaxProvision, Income: income(p)))
            .Where(y => y.Tax is not null && y.Income is > 0m)
            .ToList();
        return profitable.Count == 0 ? null : profitable.Sum(y => y.Tax!.Value) / profitable.Sum(y => y.Income!.Value);
    }

    // Cash tied up in working capital per unit of revenue growth, over the last three year-on-year steps. Yahoo's
    // "change in working capital" is a cash-flow line (an outflow is negative), so the investment is its negation.
    // Not derivable, or beyond +-100% of the revenue change (near-flat revenue over lumpy working capital) -> 0 with
    // a flag, never a silent zero.
    private const decimal MaxWorkingCapitalRatio = 1m;

    private static decimal WorkingCapitalRatio(IReadOnlyList<DcfAnnualPeriod> periods, List<string> flags)
    {
        decimal investment = 0m;
        decimal revenueChange = 0m;
        for (var i = 0; i < Math.Min(AveragingYears, periods.Count - 1); i++)
        {
            if (periods[i].ChangeInWorkingCapital is { } change)
            {
                investment -= change;
                revenueChange += periods[i].Revenue!.Value - periods[i + 1].Revenue!.Value;
            }
        }

        if (revenueChange > 0m && Math.Abs(investment / revenueChange) <= MaxWorkingCapitalRatio)
        {
            return investment / revenueChange;
        }

        flags.Add(DcfFlags.NwcAssumedZero);
        return 0m;
    }

    // --- discount rate ---

    private decimal BuildWacc(
        decimal riskFree,
        decimal beta,
        decimal taxRate,
        decimal netDebt,
        decimal? debt,
        decimal equityValue,
        DcfInputs history,
        List<string> flags)
    {
        // Shareholders are paid after lenders, so equity never costs less than the default cost of debt. A five-year
        // Yahoo beta near zero or below it (December 2026: -0.209 for one oil major against a 5.03% yield) would
        // otherwise put CAPM at or under the risk-free rate and the Gordon terminal value at many times the price.
        var costOfEquity = DcfMath.CostOfEquity(riskFree, beta, settings.EquityRiskPremium);
        var costOfEquityFloor = riskFree + settings.DefaultDebtSpread;
        if (costOfEquity < costOfEquityFloor)
        {
            costOfEquity = costOfEquityFloor;
            flags.Add(DcfFlags.CostOfEquityFloored);
        }

        if (netDebt <= 0m)
        {
            return costOfEquity;
        }

        // An interest line above the ceiling either holds finance charges that are not interest or is a distressed
        // borrower's real rate; the interest paid in cash that year tells them apart. Some IFRS filers book currency and
        // derivative losses in the line (December 2026: Eni's 8.17 billion euros were 20.5% of its 39.9 billion of debt,
        // and it paid 1.27 billion, 16% of the line), so the default cost of debt replaces it. A filer that paid most of
        // its line pays a high rate (Tullow Oil paid 216 million of its 315 million, 16.2% of a debt that has fallen
        // since), so the rate is cut to the ceiling, never replaced by the lower default, as a tax rate above its cap is.
        var interestYear = history.Annual.FirstOrDefault(p => p.InterestExpense is not null);
        var interest = interestYear?.InterestExpense;
        var ceiling = riskFree + settings.MaxDebtSpread;
        decimal preTaxCostOfDebt;
        if (interest is > 0m && debt is > 0m && interest.Value / debt.Value <= ceiling)
        {
            preTaxCostOfDebt = interest.Value / debt.Value;
        }
        else if (interest is > 0m && debt is > 0m && interestYear?.InterestPaid >= settings.MinInterestPaidShare * interest.Value)
        {
            preTaxCostOfDebt = ceiling;
            flags.Add(DcfFlags.CostOfDebtCapped);
        }
        else
        {
            preTaxCostOfDebt = riskFree + settings.DefaultDebtSpread;
            flags.Add(DcfFlags.CostOfDebtDefaulted);
        }

        // Interest is relieved at an ordinary corporate rate, not at a petroleum rate: the United Kingdom's supplementary
        // charge and Energy Profits Levy leave financing costs out (HMRC Oil Taxation Manual OT21720), and Norway's
        // special tax does not deduct them (norskpetroleum.no), so only the 30% ring-fence and the 22% corporate tax
        // shield it. December 2026: Harbour Energy's 80% rate put its after-tax cost of debt at 1.4% and its WACC at 3.9%.
        var shieldRate = taxRate;
        if (shieldRate > settings.HighTaxRate)
        {
            shieldRate = settings.HighTaxRate;
            flags.Add(DcfFlags.DebtTaxShieldCapped);
        }

        return DcfMath.Wacc(costOfEquity, preTaxCostOfDebt * (1m - shieldRate), equityValue, netDebt);
    }

    // Every projected year and the terminal value add back depreciation and subtract capex at their 3-year averages,
    // so depreciation above capex is cash the value assumes forever, while revenue grows on an asset base that shrinks.
    // December 2026: Harbour Energy's depreciation ran 32% of revenue against 21% for capex, an excess that made up 61%
    // of its free cash flow before working capital.
    private bool DepreciationAboveCapex(DcfMath.Drivers drivers)
    {
        var excess = drivers.DepreciationPct - drivers.CapexPct;
        var cashMargin = drivers.OperatingMargin * (1m - drivers.TaxRate) + excess;
        return excess > 0m && excess >= settings.DepreciationAboveCapexShare * cashMargin;
    }

    // Terminal growth never exceeds the risk-free rate or sits closer than the spread to WACC.
    private decimal CappedTerminalGrowth(decimal? riskFree, decimal wacc, List<string> flags)
    {
        var ceiling = Math.Min(riskFree ?? decimal.MaxValue, wacc - settings.TerminalGrowthWaccSpread);
        if (settings.TerminalGrowth <= ceiling)
        {
            return settings.TerminalGrowth;
        }

        flags.Add(DcfFlags.TerminalGrowthCapped);
        return ceiling;
    }

    private decimal CappedGrowth(decimal cagr, List<string> flags)
    {
        if (cagr <= settings.Year1GrowthCap)
        {
            return cagr;
        }

        flags.Add(DcfFlags.GrowthCapped);
        return settings.Year1GrowthCap;
    }

    // The 10-year Treasury yield from the shared quote path (^TNX quotes the yield in percent).
    private async Task<decimal?> RiskFreeAsync(CancellationToken ct)
    {
        var quotes = await marketData.GetQuotesAsync([TreasuryYieldSymbol], ct);
        return quotes.TryGetValue(TreasuryYieldSymbol, out var quote) && quote.Price is > 0m and < MaxPlausibleYieldPercent
            ? quote.Price / PercentScale
            : null;
    }

    // --- fallbacks to the next source the app already reads ---

    // Yahoo carries no debt or cash for some filers (December 2026: FISV, after its ticker change). The latest
    // annual balance sheet from SEC EDGAR replaces both, never one of them: net debt must come from one balance sheet.
    // Its unit must be the statements' own currency, since no rate is applied to it here.
    private async Task<ValuationBridge> FillDebtAndCashFromSecAsync(
        string ticker, ValuationBridge bridge, string statementCurrency, List<string> flags, List<string> sources, CancellationToken ct)
    {
        var facts = (await fundamentals.GetFundamentalsAsync(ticker, SecFactsPerConcept, ct)).Facts;
        if (DerivedFundamentalsMath.LatestAnnualDebtAndCash(facts) is not { } sheet
            || !string.Equals(sheet.Unit, statementCurrency, StringComparison.OrdinalIgnoreCase))
        {
            return bridge;
        }

        flags.Remove(CompsFlags.NetDebtUnavailable);
        flags.Add(DcfFlags.DebtCashFromSec);
        if (sheet.LongTermOnly)
        {
            flags.Add(DcfFlags.DebtFromLongTermLineOnly);
        }

        sources.Add(SecSource);
        return bridge with { NetDebt = sheet.Debt - sheet.Cash, Debt = sheet.Debt };
    }

    // The beta of the ticker's stored monthly returns against SPY, through Core's MarketBeta, when Yahoo has none.
    // Null when either series is not stored or fewer than 36 months are shared, never a beta from a short history.
    private async Task<decimal?> MeasureBetaAsync(string ticker, List<string> flags, List<string> sources, CancellationToken ct)
    {
        var since = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddYears(-BetaWindowYears).AddMonths(-1);
        var own = await MonthlyReturnsAsync(ticker, since, ct);
        var benchmark = await MonthlyReturnsAsync(BenchmarkTicker, since, ct);
        if (own is null || benchmark is null)
        {
            return null;
        }

        var beta = MarketBeta.Measure(own, benchmark, out var months);
        if (beta.Value is not { } value || months < RiskStatistics.ThreeYearMonths)
        {
            return null;
        }

        flags.Add(DcfFlags.BetaMeasured);
        sources.Add(StoredBarsSource);
        return Math.Round(value, RateDecimals);
    }

    private async Task<IReadOnlyList<SubPeriodReturn>?> MonthlyReturnsAsync(string ticker, DateOnly since, CancellationToken ct)
    {
        var bars = await closes.GetSinceAsync(ticker, since, ct);
        var measured = RiskStatistics.Measure([.. bars.Select(b => new ValuePoint(b.Date, b.Close))], []);
        return measured.MonthlyReturns.Count > 0 ? measured.MonthlyReturns : null;
    }

    // --- grids, cross-check ---

    private static DcfGrid BuildGrid(
        string rowAxis, string colAxis, IReadOnlyList<decimal> rows, IReadOnlyList<decimal> cols, Func<decimal, decimal, decimal?> cell)
        => new(
            rowAxis,
            colAxis,
            rows.Select(r => Math.Round(r, RateDecimals)).ToList(),
            cols.Select(c => Math.Round(c, RateDecimals)).ToList(),
            DcfMath.Grid(rows, cols, cell)
                .Select(row => (IReadOnlyList<decimal?>)row.Select(v => v is { } value ? Money(value) : (decimal?)null).ToList())
                .ToList());

    private async Task<DcfExitMultipleCrossCheck> ExitMultipleAsync(
        DcfMath.Scenario scenario,
        decimal netDebt,
        decimal shares,
        decimal toQuoted,
        List<string> flags,
        List<string> sources,
        string ticker,
        CancellationToken ct)
    {
        var peers = await comps.Handle(new GetCompsValuationQuery(ticker, null), ct);
        var multiple = peers.Multiples?.EvToEbitda;
        if (multiple is not { NotEvaluable: false, Median: { } median })
        {
            flags.Add(DcfFlags.ExitMultipleUnavailable);
            return new DcfExitMultipleCrossCheck(null, null, multiple?.NotEvaluableReason ?? peers.NotEvaluableReason ?? DcfReasons.DataUnavailable);
        }

        sources.AddRange(peers.Sources);
        var enterprise = DcfMath.EnterpriseValueAtExitMultiple(scenario, median);
        var perShare = enterprise is { } ev ? CompsMath.PerShareFromEnterpriseValue(ev, netDebt, shares) * toQuoted : null;
        if (perShare is null)
        {
            flags.Add(DcfFlags.ExitMultipleUnavailable);
        }

        return new DcfExitMultipleCrossCheck(
            Math.Round(median, MultipleDecimals),
            perShare is { } value ? Money(value) : null,
            perShare is null ? DcfReasons.NegativeEquityValue : null);
    }

    private static decimal Money(decimal value) => Math.Round(value, MoneyDecimals);
}
