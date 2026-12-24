namespace FinanceSentry.Modules.Research.Domain.Scoring;

using FinanceSentry.Modules.Research.Domain.ThesisMonitor;

/// <summary>
/// Shared EDGAR-concept mapping + pure ratio math for anything that evaluates fundamentals
/// (017's <see cref="ThesisBreakEvaluator"/> and 019's <c>FundamentalsScorer</c>). One concept
/// table, one place division-by-zero is guarded — no silent duplication of either (per 019 plan).
/// </summary>
public static class FundamentalMath
{
    public const string FiscalYearPeriod = "FY";

    public const string RevenueConcept = "Revenue";
    public const string GrossProfitConcept = "GrossProfit";
    public const string CostOfRevenueConcept = "CostOfRevenue";
    public const string DerivedGrossProfitLabel = "Gross profit (derived: revenue less cost of revenue)";
    public const string DerivedFourthQuarterNote = "derived fiscal fourth quarter: the year less its reported quarters";

    private const string FourthQuarterPeriod = "Q4";
    private const int QuartersPerYear = 4;

    private static readonly HashSet<string> AdditiveConcepts =
        new(StringComparer.Ordinal) { RevenueConcept, GrossProfitConcept, "OperatingIncome", "NetIncome" };

    // A 52/53-week fiscal year ends up to a week either side of the calendar anniversary, so the window of a
    // year's own quarters opens a little after the previous year's end — otherwise a filer that does report a
    // discrete Q4 for the previous year would be counted as a quarter of this one.
    private const int FiscalYearBoundaryToleranceDays = 10;

    public static readonly IReadOnlyDictionary<string, string> RawConceptByMetric = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [ThesisMetric.Revenue] = "Revenue",
        [ThesisMetric.NetIncome] = "NetIncome",
        [ThesisMetric.DilutedEps] = "DilutedEPS",
    };

    public static readonly IReadOnlyDictionary<string, (string Numerator, string Denominator)> MarginConceptsByMetric =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            [ThesisMetric.GrossMargin] = (GrossProfitConcept, RevenueConcept),
            [ThesisMetric.OperatingMargin] = ("OperatingIncome", "Revenue"),
            [ThesisMetric.NetMargin] = ("NetIncome", "Revenue"),
        };

    public static readonly IReadOnlyDictionary<string, string> YoyConceptByMetric = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [ThesisMetric.RevenueYoy] = "Revenue",
        [ThesisMetric.NetIncomeYoy] = "NetIncome",
        [ThesisMetric.OperatingIncomeYoy] = "OperatingIncome",
        [ThesisMetric.EpsYoy] = "DilutedEPS",
    };

    /// <summary>
    /// Newest-first, one fact per period-end, for the given concept + period cadence. Duplicate
    /// facts for one period (original + amended filing, or a comparative re-reported in a later
    /// filing) resolve deterministically: amended forms (…/A) win, then the latest filing
    /// (highest FiscalYear), then Form ordinal — never source order.
    /// For <see cref="GrossProfitConcept"/>, a period the filer reports no gross profit for is
    /// derived as revenue less cost of revenue (see <see cref="DeriveGrossProfit"/>); the quarterly
    /// <see cref="RevenueConcept"/> series gains the fiscal fourth quarter no filer tags
    /// (see <see cref="DeriveFourthQuarter"/>).
    /// </summary>
    public static IReadOnlyList<FundamentalFact> SelectPeriods(
        IReadOnlyList<FundamentalFact> facts, string concept, ThesisPeriodType periodType)
    {
        var reported = SelectReportedPeriods(facts, concept, periodType);
        if (string.Equals(concept, GrossProfitConcept, StringComparison.Ordinal))
        {
            return DeriveGrossProfit(facts, reported, periodType);
        }

        return periodType != ThesisPeriodType.Annual && string.Equals(concept, RevenueConcept, StringComparison.Ordinal)
            ? DeriveFourthQuarter(SelectReportedPeriods(facts, concept, ThesisPeriodType.Annual), reported)
            : reported;
    }

    /// <summary>
    /// What the thesis monitor reads: <see cref="SelectPeriods"/>, with the quarterly series of every concept
    /// whose quarters add up to its year (revenue, gross profit, operating income, net income) gaining the
    /// fiscal fourth quarter its filer reports only inside the year (see <see cref="DeriveFourthQuarter"/>).
    /// Not EPS: the share count moves through the year, so a remainder is not the fourth quarter's EPS.
    /// </summary>
    public static IReadOnlyList<FundamentalFact> SelectMonitorPeriods(
        IReadOnlyList<FundamentalFact> facts, string concept, ThesisPeriodType periodType)
    {
        var periods = SelectPeriods(facts, concept, periodType);
        return periodType == ThesisPeriodType.Annual || !AdditiveConcepts.Contains(concept)
            ? periods
            : DeriveFourthQuarter(SelectPeriods(facts, concept, ThesisPeriodType.Annual), periods);
    }

    // #1571: a 10-K reports the fiscal year and the 10-Qs report Q1-Q3, so a quarterly series had no fourth
    // quarter of its own: it jumped from one year's Q3 to the next year's Q1, a two-quarter window read two
    // non-adjacent quarters as consecutive, and a year-over-year pair matched a quarter with the wrong quarter a
    // year back. The chain drops year-to-date income-statement figures (FiscalDurations.ReportedPeriods), so the
    // fourth quarter is the year less the three quarters the filer reported inside it, matched by period end
    // rather than by EDGAR's fy/fp labels - a non-calendar fiscal year labels its first quarter with the year it
    // ends in.
    //
    // SelectPeriods derives it for revenue alone and SelectMonitorPeriods for every additive concept: 019's
    // quarterly scorer reads SelectPeriods, and a 10-K landing must not move its margin or growth figures.
    // Never guessed: a year missing one of its quarters, reported in another unit, or already carrying the
    // filer's own fourth quarter derives nothing.
    private static IReadOnlyList<FundamentalFact> DeriveFourthQuarter(
        IReadOnlyList<FundamentalFact> years, IReadOnlyList<FundamentalFact> reportedQuarters)
    {
        if (years.Count == 0)
        {
            return reportedQuarters;
        }

        var derived = new List<FundamentalFact>();
        foreach (var year in years)
        {
            if (reportedQuarters.Any(q => q.PeriodEnd == year.PeriodEnd))
            {
                continue;
            }

            var opens = year.PeriodEnd.AddYears(-1).AddDays(FiscalYearBoundaryToleranceDays);
            var inside = reportedQuarters
                .Where(q => q.PeriodEnd < year.PeriodEnd && q.PeriodEnd > opens)
                .ToList();
            if (inside.Count != QuartersPerYear - 1
                || inside.Any(q => !string.Equals(q.Unit, year.Unit, StringComparison.Ordinal)))
            {
                continue;
            }

            derived.Add(year with
            {
                FiscalPeriod = FourthQuarterPeriod,
                Value = year.Value - inside.Sum(q => q.Value),
                Label = $"{year.Label} ({DerivedFourthQuarterNote})",
                PeriodStart = inside.Max(q => q.PeriodEnd).AddDays(1),
            });
        }

        return derived.Count == 0
            ? reportedQuarters
            : reportedQuarters.Concat(derived).OrderByDescending(f => f.PeriodEnd).ToList();
    }

    /// <summary>
    /// <see cref="SelectPeriods"/> without any derived period: newest-first, one reported fact per period-end.
    /// What the scorer, the scanner and the dossier read, so a 10-K landing cannot move their growth figures.
    /// </summary>
    public static IReadOnlyList<FundamentalFact> SelectReportedPeriods(
        IReadOnlyList<FundamentalFact> facts, string concept, ThesisPeriodType periodType)
        => facts
            .Where(f => string.Equals(f.Concept, concept, StringComparison.Ordinal) && MatchesPeriodType(f, periodType))
            .GroupBy(f => f.PeriodEnd)
            .Select(g => g
                .OrderByDescending(f => f.Form.EndsWith("/A", StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(f => f.FiscalYear ?? int.MinValue)
                .ThenBy(f => f.Form, StringComparer.Ordinal)
                .First())
            .OrderByDescending(f => f.PeriodEnd)
            .ToList();

    // Many filers (retailers, SaaS, most IFRS reporters) tag no GrossProfit at all, only revenue and a
    // cost-of-revenue line (us-gaap CostOfRevenue / CostOfGoodsAndServicesSold / CostOfGoodsSold, ifrs-full
    // CostOfSales, all read as CostOfRevenue). A period with a reported GrossProfit keeps it - the filer's
    // own figure wins - and only the periods without one are derived, from the revenue fact of the same
    // period end and unit, carrying that revenue fact's provenance. Never zero-filled: a period missing
    // either side stays missing.
    private static IReadOnlyList<FundamentalFact> DeriveGrossProfit(
        IReadOnlyList<FundamentalFact> facts, IReadOnlyList<FundamentalFact> reported, ThesisPeriodType periodType)
    {
        var costs = SelectReportedPeriods(facts, CostOfRevenueConcept, periodType)
            .ToDictionary(f => f.PeriodEnd);
        if (costs.Count == 0)
        {
            return reported;
        }

        var reportedEnds = reported.Select(f => f.PeriodEnd).ToHashSet();
        var derived = SelectReportedPeriods(facts, RevenueConcept, periodType)
            .Where(revenue => !reportedEnds.Contains(revenue.PeriodEnd)
                              && costs.TryGetValue(revenue.PeriodEnd, out var cost)
                              && string.Equals(cost.Unit, revenue.Unit, StringComparison.Ordinal))
            .Select(revenue => revenue with
            {
                Concept = GrossProfitConcept,
                Label = DerivedGrossProfitLabel,
                Value = revenue.Value - costs[revenue.PeriodEnd].Value,
            });

        return reported.Concat(derived).OrderByDescending(f => f.PeriodEnd).ToList();
    }

    /// <summary>
    /// The fact one fiscal year before <paramref name="current"/>, paired by PERIOD END (closest
    /// period ending within ±<paramref name="toleranceDays"/> of one year earlier) — never by
    /// EDGAR's fy/fp labels, which describe the filing rather than the fact's own period and can
    /// silently misalign the pair. Deterministic: smallest distance, then earlier date.
    /// </summary>
    public static FundamentalFact? PriorYearFact(
        FundamentalFact current, IReadOnlyList<FundamentalFact> periods, int toleranceDays = 45)
    {
        var target = current.PeriodEnd.AddYears(-1);
        return periods
            .Where(p => p.PeriodEnd < current.PeriodEnd
                        && Math.Abs(p.PeriodEnd.DayNumber - target.DayNumber) <= toleranceDays)
            .OrderBy(p => Math.Abs(p.PeriodEnd.DayNumber - target.DayNumber))
            .ThenBy(p => p.PeriodEnd)
            .FirstOrDefault();
    }

    public static bool MatchesPeriodType(FundamentalFact fact, ThesisPeriodType periodType) => periodType switch
    {
        ThesisPeriodType.Annual => string.Equals(fact.FiscalPeriod, FiscalYearPeriod, StringComparison.OrdinalIgnoreCase),
        _ => fact.FiscalPeriod is not null && !string.Equals(fact.FiscalPeriod, FiscalYearPeriod, StringComparison.OrdinalIgnoreCase),
    };

    public static string Label(FundamentalFact fact)
        => fact.FiscalYear is { } year
            ? $"{year}{fact.FiscalPeriod ?? FiscalYearPeriod}"
            : fact.PeriodEnd.ToString("yyyy-MM-dd");

    /// <summary>
    /// A single period's ratio (e.g. gross margin) — null denominator/zero denominator both
    /// surface as "not evaluable" to the caller rather than throwing or defaulting to 0.
    /// </summary>
    public static decimal? SafeRatio(decimal numerator, decimal denominator)
        => denominator == 0 ? null : numerator / denominator;

    /// <summary>Year-over-year change for a same-fiscal-period pair; null when the prior value is zero.</summary>
    public static decimal? SafeYoy(decimal current, decimal prior)
        => prior == 0 ? null : (current - prior) / prior;

    /// <summary>
    /// Year-over-year growth, or null when the prior-year value is zero or negative. Off a loss the rate flips sign:
    /// GRAB's annual diluted EPS going from -0.03 to 0.06 reads as -3, a 300 percent fall, and a deepening loss
    /// reads as growth. The thesis monitor's growth triggers and the dossier's growth checks both use this rule.
    /// </summary>
    public static decimal? PositiveBaseYoy(decimal current, decimal prior)
        => prior > 0m ? (current - prior) / prior : null;

    /// <summary>
    /// Latest year-over-year change of a raw concept at the given cadence (default quarterly; matches
    /// the same fiscal period one year earlier), or null when not evaluable. Used by 019's fundamentals scorer.
    /// </summary>
    public static decimal? LatestYoy(
        IReadOnlyList<FundamentalFact> facts, string concept, ThesisPeriodType periodType = ThesisPeriodType.Quarter)
    {
        // Reported periods only, deliberately not SelectPeriods: the scorer's and the dossier's revenue growth keep
        // reading the latest REPORTED quarter against the one a year back (#1571 adds the derived fiscal Q4 for the
        // thesis monitor, so a 10-K landing must not move a candidate's score or a dossier check).
        var periods = SelectReportedPeriods(facts, concept, periodType);
        if (periods.Count == 0)
        {
            return null;
        }

        var latest = periods[0];
        var prior = PriorYearFact(latest, periods);
        if (prior is null)
        {
            return null;
        }

        // Growth off a loss-making base is meaningless ((cur - prior) / prior flips sign: a loss-to-profit
        // turnaround reads as a collapse). Annual basis treats it as not evaluable; the quarterly path
        // keeps its historical behaviour so domestic filers score exactly as before.
        return periodType == ThesisPeriodType.Annual && prior.Value < 0 ? null : SafeYoy(latest.Value, prior.Value);
    }

    /// <summary>Latest margin (numerator/denominator) of the given cadence, or null when not evaluable.</summary>
    public static decimal? LatestMargin(
        IReadOnlyList<FundamentalFact> facts, string numeratorConcept, string denominatorConcept,
        ThesisPeriodType periodType = ThesisPeriodType.Quarter)
    {
        var margins = MarginSeries(facts, numeratorConcept, denominatorConcept, periodType);
        return margins.Count == 0 ? null : margins[0].Margin;
    }

    /// <summary>
    /// Change in margin between the latest period and the period <paramref name="lookback"/> periods
    /// earlier (default 4 quarters = one year; pass 1 with annual periods). Null when fewer than
    /// <paramref name="lookback"/>+1 margins exist.
    /// </summary>
    public static decimal? MarginTrend(
        IReadOnlyList<FundamentalFact> facts, string numeratorConcept, string denominatorConcept, int lookback = 4,
        ThesisPeriodType periodType = ThesisPeriodType.Quarter)
    {
        var margins = MarginSeries(facts, numeratorConcept, denominatorConcept, periodType);
        return margins.Count <= lookback ? null : margins[0].Margin - margins[lookback].Margin;
    }

    private static IReadOnlyList<(DateOnly PeriodEnd, decimal Margin)> MarginSeries(
        IReadOnlyList<FundamentalFact> facts, string numeratorConcept, string denominatorConcept,
        ThesisPeriodType periodType)
    {
        var numerators = SelectPeriods(facts, numeratorConcept, periodType);
        var denominators = SelectPeriods(facts, denominatorConcept, periodType)
            .ToDictionary(f => f.PeriodEnd, f => f.Value);

        var series = new List<(DateOnly, decimal)>();
        foreach (var num in numerators)
        {
            if (denominators.TryGetValue(num.PeriodEnd, out var denom))
            {
                var margin = SafeRatio(num.Value, denom);
                if (margin is not null)
                {
                    series.Add((num.PeriodEnd, margin.Value));
                }
            }
        }

        return series;
    }
}
