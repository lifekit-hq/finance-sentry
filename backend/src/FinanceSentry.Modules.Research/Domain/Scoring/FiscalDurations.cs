namespace FinanceSentry.Modules.Research.Domain.Scoring;

/// <summary>
/// Where an XBRL duration fact sits in its filer's fiscal calendar, read from the fact's own start and end
/// rather than from EDGAR's <c>fp</c> label, which names the filing it came from: a 10-Q tags its six-month
/// year-to-date figure Q2 like its quarter, and a 10-K that lists each quarter (Accenture's does) tags all
/// four FY beside the year itself. Pure and deterministic.
/// </summary>
public static class FiscalDurations
{
    public const int MaxQuarters = 4;

    // 91 days a quarter, give or take 20: a 52/53-week filer's 12- and 16-week quarters (Kroger's first quarter
    // ends 111 days after it starts) still read as one.
    private const int DaysPerQuarter = 91;
    private const int QuarterToleranceDays = 20;

    /// <summary>
    /// How many quarters a duration spans (1-4), or null when it is none of a quarter, half, nine months or year,
    /// or carries no <see cref="FundamentalFact.PeriodStart"/>.
    /// </summary>
    public static int? QuartersIn(FundamentalFact fact)
    {
        if (fact.PeriodStart is not { } start)
        {
            return null;
        }

        var days = fact.PeriodEnd.DayNumber - start.DayNumber;
        for (var quarters = 1; quarters <= MaxQuarters; quarters++)
        {
            if (Math.Abs(days - (quarters * DaysPerQuarter)) <= QuarterToleranceDays)
            {
                return quarters;
            }
        }

        return null;
    }

    /// <summary>The first day of each fiscal year seen: every half-year, nine-month and full-year duration begins on one.</summary>
    public static IReadOnlyList<DateOnly> YearStarts(IEnumerable<FundamentalFact> durations)
        => durations
            .Where(f => QuartersIn(f) is > 1)
            .Select(f => f.PeriodStart!.Value)
            .Distinct()
            .ToList();

    /// <summary>
    /// Q1..Q4 of a one-quarter duration: its offset from the fiscal-year start it falls in, or - with no year
    /// start known - the filing's own Q1..Q3 label. Null when the quarter cannot be placed.
    /// </summary>
    public static string? QuarterLabel(FundamentalFact fact, IReadOnlyList<DateOnly> yearStarts)
    {
        var start = fact.PeriodStart!.Value;
        var yearStart = yearStarts.Where(s => s <= start.AddDays(QuarterToleranceDays)).OrderByDescending(s => s).FirstOrDefault();
        if (yearStart != default)
        {
            var offset = (int)Math.Round((start.DayNumber - yearStart.DayNumber) / (double)DaysPerQuarter);
            if (offset >= 0)
            {
                // Modulo: a quarter of a later year with no year-to-date fact of its own still counts from a known start.
                return $"Q{(offset % MaxQuarters) + 1}";
            }
        }

        return fact.FiscalPeriod is ['Q', >= '1' and <= '3'] ? fact.FiscalPeriod : null;
    }

    /// <summary>A twelve-month figure in a 10-Q is a trailing-twelve-month one, not a fiscal year: only an annual filing's twelve months is the year.</summary>
    public static bool IsInterimForm(string form) => form.StartsWith("10-Q", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// One fact per reported period of an income-statement or balance-sheet concept, newest first: a one-quarter
    /// duration labelled Q1-Q4 by where it starts in the fiscal year, an annual filing's twelve months labelled FY.
    /// Year-to-date figures and a 10-Q's trailing twelve months are not periods of their own and are left out.
    /// A fact with no start (a balance-sheet instant) keeps its filing's label. Duplicates of one period (the
    /// comparative a later filing repeats, a restatement, a second tag) keep the last read, so a later tag wins.
    /// </summary>
    public static IReadOnlyList<FundamentalFact> ReportedPeriods(IReadOnlyList<FundamentalFact> facts)
    {
        var yearStarts = YearStarts(facts);
        return facts
            .Select(f => f.PeriodStart is null ? f : Place(f, yearStarts))
            .OfType<FundamentalFact>()
            .GroupBy(f => (f.PeriodEnd, f.FiscalPeriod))
            .Select(g => g.Last())
            .OrderByDescending(f => f.PeriodEnd)
            .ToList();
    }

    private static FundamentalFact? Place(FundamentalFact fact, IReadOnlyList<DateOnly> yearStarts) => QuartersIn(fact) switch
    {
        1 => QuarterLabel(fact, yearStarts) is { } label ? fact with { FiscalPeriod = label } : null,
        MaxQuarters when !IsInterimForm(fact.Form) => fact with { FiscalPeriod = FundamentalMath.FiscalYearPeriod },
        _ => null,
    };
}
