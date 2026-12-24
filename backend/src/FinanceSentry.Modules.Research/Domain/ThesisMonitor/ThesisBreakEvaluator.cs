namespace FinanceSentry.Modules.Research.Domain.ThesisMonitor;

using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain.Scoring;

/// <summary>
/// Pure, deterministic evaluation of a single <see cref="ThesisInvalidationTrigger"/> against a
/// target ticker's fundamentals and/or price history. No EF, no HTTP, no LLM — the spine of the
/// thesis-break monitor (FR-006/FR-007/SC-001/SC-002). Concept mapping + period selection live in
/// <see cref="FundamentalMath"/>, shared with 019's fundamentals scorer.
/// </summary>
public static class ThesisBreakEvaluator
{
    private const string FiscalYearPeriod = FundamentalMath.FiscalYearPeriod;
    private const string ThresholdCurrency = "USD";

    private static readonly IReadOnlyDictionary<string, string> RawConceptByMetric = FundamentalMath.RawConceptByMetric;

    private static readonly IReadOnlyDictionary<string, (string Numerator, string Denominator)> MarginConceptsByMetric =
        FundamentalMath.MarginConceptsByMetric;

    private static readonly IReadOnlyDictionary<string, string> YoyConceptByMetric = FundamentalMath.YoyConceptByMetric;

    public static TriggerVerdict Evaluate(
        ThesisInvalidationTrigger trigger,
        DateTimeOffset thesisCreatedAt,
        IReadOnlyList<FundamentalFact> fundamentals,
        IReadOnlyList<DailyClose> dailyCloses,
        decimal? entryPrice = null,
        IReadOnlyList<DailyClose>? benchmarkCloses = null)
    {
        if (!ThesisTriggerEvaluability.IsStructurallyEvaluable(trigger, out var reason))
        {
            return new TriggerVerdict.NonEvaluable(reason!);
        }

        if (ThesisMetric.IsRelativeMetric(trigger.Metric))
        {
            return EvaluateRelativeReturn(trigger, dailyCloses, benchmarkCloses ?? []);
        }

        return ThesisMetric.IsPriceMetric(trigger.Metric)
            ? EvaluatePrice(trigger, thesisCreatedAt, dailyCloses, entryPrice)
            : EvaluateFundamentals(trigger, fundamentals);
    }

    private static TriggerVerdict EvaluateFundamentals(
        ThesisInvalidationTrigger trigger, IReadOnlyList<FundamentalFact> fundamentals)
    {
        if (RawConceptByMetric.TryGetValue(trigger.Metric, out var rawConcept))
        {
            return EvaluateRaw(trigger, fundamentals, rawConcept);
        }

        if (MarginConceptsByMetric.TryGetValue(trigger.Metric, out var marginConcepts))
        {
            return EvaluateMargin(trigger, fundamentals, marginConcepts.Numerator, marginConcepts.Denominator);
        }

        if (YoyConceptByMetric.TryGetValue(trigger.Metric, out var yoyConcept))
        {
            return EvaluateYoy(trigger, fundamentals, yoyConcept);
        }

        return new TriggerVerdict.NonEvaluable(NonEvaluableReason.UnsupportedMetric);
    }

    private static TriggerVerdict EvaluateRaw(
        ThesisInvalidationTrigger trigger, IReadOnlyList<FundamentalFact> fundamentals, string concept)
    {
        var periods = SelectPeriods(fundamentals, concept, trigger.PeriodType);
        if (periods.Count == 0)
        {
            return NotReported(fundamentals, trigger.PeriodType);
        }

        if (periods.Count < trigger.ConsecutivePeriods)
        {
            return new TriggerVerdict.NonEvaluable(NonEvaluableReason.InsufficientPeriods);
        }

        var window = periods.Take(trigger.ConsecutivePeriods).ToList();
        if (!AreAdjacent(window.Select(f => f.PeriodEnd), trigger.PeriodType))
        {
            return new TriggerVerdict.NonEvaluable(NonEvaluableReason.InsufficientPeriods);
        }

        var foreignCurrency = window
            .Select(f => CurrencyOf(f.Unit))
            .FirstOrDefault(c => !string.Equals(c, ThresholdCurrency, StringComparison.OrdinalIgnoreCase));
        if (foreignCurrency is not null)
        {
            return new TriggerVerdict.NonEvaluable(NonEvaluableReason.CurrencyMismatch(foreignCurrency));
        }

        var values = window.Select(f => f.Value).ToArray();
        var labels = window.Select(Label).ToArray();

        return BuildVerdict(trigger, values, labels);
    }

    private static TriggerVerdict EvaluateMargin(
        ThesisInvalidationTrigger trigger,
        IReadOnlyList<FundamentalFact> fundamentals,
        string numeratorConcept,
        string denominatorConcept)
    {
        var numeratorPeriods = SelectPeriods(fundamentals, numeratorConcept, trigger.PeriodType);
        var denominatorPeriods = SelectPeriods(fundamentals, denominatorConcept, trigger.PeriodType)
            .ToDictionary(f => f.PeriodEnd);

        if (numeratorPeriods.Count == 0 || denominatorPeriods.Count == 0)
        {
            return NotReported(fundamentals, trigger.PeriodType);
        }

        var values = new List<decimal>();
        var labels = new List<string>();
        var ends = new List<DateOnly>();

        foreach (var fact in numeratorPeriods)
        {
            if (values.Count == trigger.ConsecutivePeriods)
            {
                break;
            }

            if (!denominatorPeriods.TryGetValue(fact.PeriodEnd, out var denominatorFact))
            {
                continue;
            }

            if (denominatorFact.Value == 0)
            {
                return new TriggerVerdict.NonEvaluable(NonEvaluableReason.DivideByZero);
            }

            values.Add(fact.Value / denominatorFact.Value);
            labels.Add(Label(fact));
            ends.Add(fact.PeriodEnd);
        }

        if (values.Count < trigger.ConsecutivePeriods || !AreAdjacent(ends, trigger.PeriodType))
        {
            return new TriggerVerdict.NonEvaluable(NonEvaluableReason.InsufficientPeriods);
        }

        return BuildVerdict(trigger, [.. values], [.. labels]);
    }

    private static TriggerVerdict EvaluateYoy(
        ThesisInvalidationTrigger trigger, IReadOnlyList<FundamentalFact> fundamentals, string concept)
    {
        var periods = SelectPeriods(fundamentals, concept, trigger.PeriodType);
        if (periods.Count == 0)
        {
            return NotReported(fundamentals, trigger.PeriodType);
        }

        var values = new List<decimal>();
        var labels = new List<string>();
        var ends = new List<DateOnly>();

        foreach (var fact in periods)
        {
            if (values.Count == trigger.ConsecutivePeriods)
            {
                break;
            }

            // Pair by PeriodEnd, not by EDGAR fy/fp labels — those describe the filing, not the
            // fact's own period, and can silently misalign the YoY pair (2026-07-08 review).
            var prior = Scoring.FundamentalMath.PriorYearFact(fact, periods);
            if (prior is null)
            {
                continue;
            }

            if (FundamentalMath.PositiveBaseYoy(fact.Value, prior.Value) is not { } growth)
            {
                return new TriggerVerdict.NonEvaluable(NonEvaluableReason.NonPositiveBase);
            }

            values.Add(growth);
            labels.Add(Label(fact));
            ends.Add(fact.PeriodEnd);
        }

        if (values.Count < trigger.ConsecutivePeriods || !AreAdjacent(ends, trigger.PeriodType))
        {
            return new TriggerVerdict.NonEvaluable(NonEvaluableReason.InsufficientPeriods);
        }

        return BuildVerdict(trigger, [.. values], [.. labels]);
    }

    private static TriggerVerdict EvaluatePrice(
        ThesisInvalidationTrigger trigger,
        DateTimeOffset thesisCreatedAt,
        IReadOnlyList<DailyClose> dailyCloses,
        decimal? entryPrice = null)
    {
        var since = DateOnly.FromDateTime(thesisCreatedAt.UtcDateTime);
        var closes = dailyCloses.Where(c => c.Date >= since).OrderBy(c => c.Date).ToList();

        if (closes.Count == 0)
        {
            return new TriggerVerdict.NonEvaluable(NonEvaluableReason.NoPriceHistory);
        }

        // One reading per calendar period (#1517): consecutivePeriods counts quarters or years, honouring
        // periodType, not trading days. Each period contributes its last close (the in-progress period
        // contributes the latest close seen so far). The baseline still anchors to the entry price.
        var readings = SamplePeriodReadings(closes, trigger.PeriodType);
        if (readings.Count < trigger.ConsecutivePeriods)
        {
            // #1571: the window is short because the thesis is young, not because data is missing — the price
            // history behind it is complete. A breach needs the condition to hold over EVERY period of the
            // window (BuildVerdict), so a window not yet full cannot breach: that is a verdict (held), not a
            // blind spot. Reporting insufficient_periods here made every quarterly price trigger unmonitorable
            // for its first quarters and raised a monitoring-blind alert on complete data.
            return new TriggerVerdict.Held();
        }

        var trailing = readings.TakeLast(trigger.ConsecutivePeriods).ToList();
        var values = new decimal[trailing.Count];
        var labels = new string[trailing.Count];

        for (var i = 0; i < trailing.Count; i++)
        {
            var day = trailing[i].Close;

            // price_drawdown: anchor to entryPrice when recorded (FR-draw-1).
            // If entryPrice is absent, fall back to the first close on/after thesis creation — a
            // closer proxy to entry than the rolling max, which was anchored to the all-time peak
            // and caused false breaks for beaten-down names (e.g. MHPC reported 0.84 vs ~0.10).
            // price_return always anchors to the first close (unchanged behaviour).
            var baseline = trigger.Metric == ThesisMetric.PriceDrawdown
                ? entryPrice ?? closes[0].Close
                : closes[0].Close;

            if (baseline == 0)
            {
                return new TriggerVerdict.NonEvaluable(NonEvaluableReason.DivideByZero);
            }

            values[i] = trigger.Metric == ThesisMetric.PriceDrawdown
                ? (baseline - day.Close) / baseline
                : (day.Close - baseline) / baseline;
            labels[i] = trailing[i].Label;
        }

        return BuildVerdict(trigger, values, labels);
    }

    private readonly record struct PeriodReading(DailyClose Close, string Label);

    /// <summary>
    /// Collapses date-ordered closes to one reading per calendar quarter or year: the period's last close,
    /// labelled with its period and date (e.g. "2026-Q3 (2026-09-30)").
    /// </summary>
    private static List<PeriodReading> SamplePeriodReadings(IReadOnlyList<DailyClose> orderedCloses, ThesisPeriodType periodType)
        => orderedCloses
            .GroupBy(c => periodType == ThesisPeriodType.Annual
                ? (c.Date.Year, 0)
                : (c.Date.Year, (c.Date.Month - 1) / 3 + 1))
            .Select(g => g.Last())
            .Select(c => new PeriodReading(
                c,
                periodType == ThesisPeriodType.Annual
                    ? $"{c.Date.Year} ({c.Date:yyyy-MM-dd})"
                    : $"{c.Date.Year}-Q{(c.Date.Month - 1) / 3 + 1} ({c.Date:yyyy-MM-dd})"))
            .ToList();

    /// <summary>
    /// relative_return (#697): excess return = subject's trailing <see cref="ThesisInvalidationTrigger.WindowDays"/>
    /// return minus the benchmark's return over the identical trailing window, sampled once per of
    /// the last <see cref="ThesisInvalidationTrigger.ConsecutivePeriods"/> trading days — reusing the
    /// same "sustained" ALL-must-breach rule as price_drawdown/price_return in <see cref="BuildVerdict"/>.
    /// </summary>
    private static TriggerVerdict EvaluateRelativeReturn(
        ThesisInvalidationTrigger trigger,
        IReadOnlyList<DailyClose> subjectCloses,
        IReadOnlyList<DailyClose> benchmarkCloses)
    {
        var subject = subjectCloses.OrderBy(c => c.Date).ToList();
        if (subject.Count == 0)
        {
            return new TriggerVerdict.NonEvaluable(NonEvaluableReason.NoPriceHistory);
        }

        if (benchmarkCloses.Count == 0)
        {
            return new TriggerVerdict.NonEvaluable(NonEvaluableReason.NoBenchmarkHistory);
        }

        var benchmarkByDate = benchmarkCloses.ToDictionary(c => c.Date, c => c.Close);
        var windowDays = trigger.WindowDays!.Value;

        if (subject.Count < windowDays + trigger.ConsecutivePeriods)
        {
            return new TriggerVerdict.NonEvaluable(NonEvaluableReason.InsufficientPeriods);
        }

        var startIndex = subject.Count - trigger.ConsecutivePeriods;
        var values = new decimal[trigger.ConsecutivePeriods];
        var labels = new string[trigger.ConsecutivePeriods];

        for (var i = 0; i < trigger.ConsecutivePeriods; i++)
        {
            var day = subject[startIndex + i];
            var past = subject[startIndex + i - windowDays];

            if (past.Close == 0 ||
                !benchmarkByDate.TryGetValue(day.Date, out var benchNow) ||
                !benchmarkByDate.TryGetValue(past.Date, out var benchPast) ||
                benchPast == 0)
            {
                return new TriggerVerdict.NonEvaluable(NonEvaluableReason.NoBenchmarkHistory);
            }

            var subjectReturn = (day.Close - past.Close) / past.Close;
            var benchmarkReturn = (benchNow - benchPast) / benchPast;
            values[i] = subjectReturn - benchmarkReturn;
            labels[i] = day.Date.ToString("yyyy-MM-dd");
        }

        return BuildVerdict(trigger, values, labels);
    }

    private static TriggerVerdict BuildVerdict(
        ThesisInvalidationTrigger trigger, decimal[] values, string[] labels)
    {
        var allBreach = values.All(v => Breaches(v, trigger.Direction, trigger.Threshold));

        return allBreach
            ? new TriggerVerdict.Breached(trigger.Metric, values, labels, trigger.Threshold, trigger.Direction)
            : new TriggerVerdict.Held();
    }

    private static bool Breaches(decimal value, string direction, decimal threshold) => direction switch
    {
        ThesisTriggerDirection.LessThan => value < threshold,
        ThesisTriggerDirection.GreaterThan => value > threshold,
        _ => false,
    };

    // "Consecutive" means adjacent fiscal periods (#1569): a window whose readings skip a period — a quarter
    // dropped because it has no prior-year pair or no denominator — is not evidence of a sustained condition,
    // so it cannot be evaluated. Ends are newest-first; a 52/53-week year keeps every gap inside the bounds, and
    // so does a 16-week first quarter (Kroger's 112 days) beside 12-week ones, while a skipped quarter's ~182 does not.
    private const int MinQuarterGapDays = 80;
    private const int MaxQuarterGapDays = 120;
    private const int MinYearGapDays = 350;
    private const int MaxYearGapDays = 380;

    private static bool AreAdjacent(IEnumerable<DateOnly> endsNewestFirst, ThesisPeriodType periodType)
    {
        var (min, max) = periodType == ThesisPeriodType.Annual
            ? (MinYearGapDays, MaxYearGapDays)
            : (MinQuarterGapDays, MaxQuarterGapDays);
        var ends = endsNewestFirst.ToList();
        for (var i = 1; i < ends.Count; i++)
        {
            var gap = ends[i - 1].DayNumber - ends[i].DayNumber;
            if (gap < min || gap > max)
            {
                return false;
            }
        }

        return true;
    }

    private static IReadOnlyList<FundamentalFact> SelectPeriods(
        IReadOnlyList<FundamentalFact> facts, string concept, ThesisPeriodType periodType)
        => FundamentalMath.SelectMonitorPeriods(facts, concept, periodType);

    // The chain hands each basis whole to one source, so facts on the trigger's basis with none for its concept mean
    // that source serves the name but not this line; only a basis with no facts at all is a name without fundamentals.
    private static TriggerVerdict.NonEvaluable NotReported(
        IReadOnlyList<FundamentalFact> facts, ThesisPeriodType periodType)
        => new(facts.Any(f => FundamentalMath.MatchesPeriodType(f, periodType))
            ? NonEvaluableReason.ConceptNotReported
            : NonEvaluableReason.NoFundamentals);

    private static string Label(FundamentalFact fact) => FundamentalMath.Label(fact);

    // EPS units carry a per-share suffix ("USD/shares", "CNY/shares"): the currency is the part before it.
    private static string CurrencyOf(string unit) => unit.Split('/')[0].Trim();
}
