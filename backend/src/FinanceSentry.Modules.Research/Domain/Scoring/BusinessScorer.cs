namespace FinanceSentry.Modules.Research.Domain.Scoring;

using System.Globalization;
using FinanceSentry.Modules.Research.Application.Services;

/// <summary>
/// The Business reading (verdict rules v3): five checks, each 0 to 100, over the last three fiscal years where the figures
/// exist. Business is the average of the scored checks, unread when fewer than <see cref="VerdictOptions.MinBusinessChecks"/>
/// could be scored. Pure and deterministic. A figure the filings do not carry leaves its check unread, never zero; a check
/// that does not fit a bank, broker or insurer is left out and named. A failed Strength check, or cash burn with no profit,
/// holds Business below the BUY bar. Scales and bars are <see cref="BusinessThresholds"/>, each cited there.
/// </summary>
public static class BusinessScorer
{
    private const decimal PercentScale = 100m;

    public const string StrengthFailedCap = "strength_failed";
    public const string CashBurnCap = "cash_burn_no_profit";

    public static BusinessReading Score(BusinessInputs inputs, VerdictOptions options)
    {
        var t = options.Business;
        var years = inputs.Years;
        var checks = new List<BusinessCheck>
        {
            inputs.IsFinancial ? LeftOut(BusinessCheckIds.Profit, "operating and free-cash-flow margins do not describe a bank, broker or insurer") : Profit(inputs, t),
            inputs.IsFinancial ? ReturnOnEquity(years, t) : ReturnOnCapital(years, t),
            Growth(inputs, t),
            inputs.IsFinancial ? LeftOut(BusinessCheckIds.Strength, "net debt over EBITDA and interest cover do not describe a bank, broker or insurer, whose debt is its raw material") : Strength(years, t),
            Dilution(years, t),
        };

        var scored = checks.Where(c => c.State == BusinessCheckState.Scored).ToList();
        if (scored.Count < options.MinBusinessChecks)
        {
            return new BusinessReading(
                null, checks, years.Count, null,
                $"only {scored.Count} of {BusinessCheckIds.All.Count} checks could be scored; {options.MinBusinessChecks} are needed");
        }

        var score = (int)Math.Round(scored.Average(c => c.Score!.Value), MidpointRounding.AwayFromZero);
        string? cap = null;
        if (checks.Any(c => c.Failed))
        {
            cap = StrengthFailedCap;
        }
        else if (BurnsCashWithoutProfit(years))
        {
            cap = CashBurnCap;
        }

        if (cap is not null && score > options.CappedBusinessMax)
        {
            score = options.CappedBusinessMax;
        }

        return new BusinessReading(score, checks, years.Count, cap, null);
    }

    private static BusinessCheck Profit(BusinessInputs inputs, BusinessThresholds t)
    {
        var parts = new List<decimal>();
        var detail = new List<string>();
        var values = new Dictionary<string, string?>();

        var margins = inputs.Years.Where(y => y.Revenue is > 0m && y.OperatingIncome is not null)
            .Select(y => y.OperatingIncome!.Value / y.Revenue!.Value * PercentScale).ToList();
        if (margins.Count > 0)
        {
            var average = margins.Average();
            parts.Add(t.OperatingMarginPct.Score(average));
            values["operating_margin_pct"] = Fmt(average);
            detail.Add($"operating margin {Fmt(average)}% over {margins.Count} year(s)");
        }

        var fcf = inputs.Years.Where(y => y.Revenue is > 0m && y.OperatingCashFlow is not null && y.Capex is not null)
            .Select(y => (y.OperatingCashFlow!.Value - y.Capex!.Value) / y.Revenue!.Value * PercentScale).ToList();
        if (fcf.Count > 0)
        {
            var average = fcf.Average();
            parts.Add(t.FreeCashFlowMarginPct.Score(average));
            values["free_cash_flow_margin_pct"] = Fmt(average);
            detail.Add($"free-cash-flow margin {Fmt(average)}% over {fcf.Count} year(s)");
        }

        if (inputs.GrossMarginLatest is { } gross)
        {
            parts.Add(t.GrossMarginPct.Score(gross * PercentScale));
            values["gross_margin_pct"] = Fmt(gross * PercentScale);
            detail.Add($"gross margin {Fmt(gross * PercentScale)}%");
        }

        if (inputs.GrossMarginTrend is { } trend)
        {
            parts.Add(t.GrossMarginTrendPoints.Score(trend * PercentScale));
            values["gross_margin_trend_points"] = Fmt(trend * PercentScale);
            detail.Add($"gross margin change {Fmt(trend * PercentScale)} points");
        }

        // Without an operating or cash margin the check would rest on gross margin alone: that is not a profit reading.
        return margins.Count == 0 && fcf.Count == 0
            ? Unread(BusinessCheckIds.Profit, "no operating income or cash flow with revenue in the filings", values)
            : Scored(BusinessCheckIds.Profit, parts.Average(), string.Join("; ", detail), values);
    }

    private static BusinessCheck ReturnOnCapital(IReadOnlyList<BusinessYear> years, BusinessThresholds t)
    {
        var read = years.Where(y => y.Roic is not null).Select(y => y.Roic!.Value * PercentScale).ToList();
        if (read.Count == 0)
        {
            return Unread(BusinessCheckIds.Return, "return on invested capital could not be formed from the filings", NoInputs);
        }

        var average = read.Average();
        return Scored(
            BusinessCheckIds.Return,
            t.ReturnOnCapitalPct.Score(average),
            $"return on invested capital {Fmt(average)}% averaged over {read.Count} year(s)",
            new Dictionary<string, string?> { ["return_on_invested_capital_pct"] = Fmt(average) });
    }

    private static BusinessCheck ReturnOnEquity(IReadOnlyList<BusinessYear> years, BusinessThresholds t)
    {
        var read = years.Where(y => y.Roe is not null).Select(y => y.Roe!.Value * PercentScale).ToList();
        if (read.Count == 0)
        {
            return Unread(BusinessCheckIds.Return, "return on equity could not be formed from the filings", NoInputs);
        }

        var average = read.Average();
        return Scored(
            BusinessCheckIds.Return,
            t.ReturnOnEquityPct.Score(average),
            $"return on equity {Fmt(average)}% averaged over {read.Count} year(s), standing in for return on invested capital",
            new Dictionary<string, string?> { ["return_on_equity_pct"] = Fmt(average) });
    }

    private static BusinessCheck Growth(BusinessInputs inputs, BusinessThresholds t)
    {
        var parts = new List<decimal>();
        var detail = new List<string>();
        var values = new Dictionary<string, string?>();

        var withRevenue = inputs.Years.Where(y => y.Revenue is > 0m).ToList();
        if (withRevenue.Count >= 2)
        {
            var newest = withRevenue[0];
            var oldest = withRevenue[^1];
            var span = (newest.PeriodEnd.DayNumber - oldest.PeriodEnd.DayNumber) / 365.25;
            if (span > 0)
            {
                var cagr = ((decimal)Math.Pow((double)(newest.Revenue!.Value / oldest.Revenue!.Value), 1 / span) - 1m) * PercentScale;
                parts.Add(t.RevenueGrowthPct.Score(cagr));
                values["revenue_cagr_pct"] = Fmt(cagr);
                detail.Add($"revenue growth {Fmt(cagr)}% a year over {Fmt((decimal)span)} years");
            }
        }

        if (inputs.RevenueYoy is { } revenue)
        {
            parts.Add(t.RevenueGrowthPct.Score(revenue * PercentScale));
            values["revenue_yoy_pct"] = Fmt(revenue * PercentScale);
            detail.Add($"latest revenue growth {Fmt(revenue * PercentScale)}%");
        }

        if (inputs.EpsYoy is { } eps)
        {
            parts.Add(t.EpsGrowthPct.Score(eps * PercentScale));
            values["eps_yoy_pct"] = Fmt(eps * PercentScale);
            detail.Add($"latest EPS growth {Fmt(eps * PercentScale)}%");
        }

        return parts.Count == 0
            ? Unread(BusinessCheckIds.Growth, "no revenue or EPS growth could be read", values)
            : Scored(BusinessCheckIds.Growth, parts.Average(), string.Join("; ", detail), values);
    }

    private static BusinessCheck Strength(IReadOnlyList<BusinessYear> years, BusinessThresholds t)
    {
        var latest = years.FirstOrDefault(y => y.NetDebt is not null);
        if (latest is null)
        {
            return Unread(BusinessCheckIds.Strength, "debt and cash could not be read from the filings", NoInputs);
        }

        var values = new Dictionary<string, string?> { ["net_debt"] = Fmt(latest.NetDebt!.Value) };
        var parts = new List<decimal>();
        var detail = new List<string>();
        var failed = false;

        if (latest.NetDebt <= 0m)
        {
            parts.Add(t.NetDebtToEbitda.Score(0m));
            detail.Add("net cash");
        }
        else if (latest.Ebitda is { } ebitda && ebitda > 0m)
        {
            var ratio = latest.NetDebt!.Value / ebitda;
            parts.Add(t.NetDebtToEbitda.Score(ratio));
            values["net_debt_to_ebitda"] = Fmt(ratio);
            detail.Add($"net debt {Fmt(ratio)} times EBITDA");
            failed |= ratio >= t.StrengthFailsAtNetDebtToEbitda;
        }
        else if (latest.Ebitda is not null)
        {
            parts.Add(0m);
            values["ebitda"] = Fmt(latest.Ebitda.Value);
            detail.Add("net debt with no positive EBITDA to carry it");
            failed = true;
        }

        if (latest.OperatingIncome is { } operating && latest.InterestExpense is > 0m)
        {
            var cover = operating / latest.InterestExpense.Value;
            parts.Add(t.InterestCover.Score(cover));
            values["interest_cover"] = Fmt(cover);
            detail.Add($"interest cover {Fmt(cover)} times");
            failed |= cover < t.StrengthFailsBelowInterestCover;
        }

        // The weakest link: a company comfortable on one bar and failing the other is not strong.
        return parts.Count == 0
            ? Unread(BusinessCheckIds.Strength, "net debt cannot be measured against earnings: no EBITDA in the filings", values)
            : Scored(BusinessCheckIds.Strength, parts.Min(), string.Join("; ", detail), values) with { Failed = failed };
    }

    private static BusinessCheck Dilution(IReadOnlyList<BusinessYear> years, BusinessThresholds t)
    {
        var shares = years.Where(y => y.DilutedShares is > 0m).ToList();
        if (shares.Count < 2)
        {
            return Unread(BusinessCheckIds.Dilution, "the diluted share count is in fewer than two fiscal years", NoInputs);
        }

        var newest = shares[0];
        var oldest = shares[^1];
        var span = (newest.PeriodEnd.DayNumber - oldest.PeriodEnd.DayNumber) / 365.25;
        if (span <= 0)
        {
            return Unread(BusinessCheckIds.Dilution, "the share counts are from one date", NoInputs);
        }

        var perYear = ((decimal)Math.Pow((double)(newest.DilutedShares!.Value / oldest.DilutedShares!.Value), 1 / span) - 1m) * PercentScale;
        return Scored(
            BusinessCheckIds.Dilution,
            t.ShareCountChangePctPerYear.Score(perYear),
            $"diluted share count changed {Fmt(perYear)}% a year over {Fmt((decimal)span)} years",
            new Dictionary<string, string?> { ["share_count_change_pct_per_year"] = Fmt(perYear) });
    }

    private static bool BurnsCashWithoutProfit(IReadOnlyList<BusinessYear> years)
    {
        var latest = years.FirstOrDefault(y => y.OperatingIncome is not null && y.OperatingCashFlow is not null && y.Capex is not null);
        return latest is not null
            && latest.OperatingIncome < 0m
            && latest.OperatingCashFlow!.Value - latest.Capex!.Value < 0m;
    }

    private static BusinessCheck Scored(string id, decimal score, string detail, IReadOnlyDictionary<string, string?> inputs) =>
        new(id, BusinessCheckState.Scored, (int)Math.Round(Math.Clamp(score, 0m, 100m), MidpointRounding.AwayFromZero), detail, inputs);

    private static BusinessCheck Unread(string id, string reason, IReadOnlyDictionary<string, string?> inputs) =>
        new(id, BusinessCheckState.Unread, null, reason, inputs);

    private static BusinessCheck LeftOut(string id, string reason) =>
        new(id, BusinessCheckState.LeftOut, null, reason, new Dictionary<string, string?>());

    private static readonly IReadOnlyDictionary<string, string?> NoInputs = new Dictionary<string, string?>();

    private static string Fmt(decimal value) => decimal.Round(value, 1).ToString("0.#", CultureInfo.InvariantCulture);
}
