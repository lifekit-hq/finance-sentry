namespace FinanceSentry.Modules.Research.Domain.Scoring;

using System.Globalization;
using FinanceSentry.Modules.Research.Domain.Fundamentals;

/// <summary>
/// Cash-flow handling for <c>get_fundamentals</c> (#1376). XBRL cash-flow facts are durations measured
/// from the fiscal-year start (a Q2 10-Q reports six months, a Q3 nine, the 10-K twelve), so a quarter is
/// not a reported fact: it is the year-to-date figure less the previous year-to-date figure of the same
/// year (Q4 = the full year less nine months). Pure and deterministic; a quarter whose subtrahend is
/// missing is left out, never zero-filled.
/// </summary>
public static class CashFlowMath
{
    public const string OperatingCashFlowConcept = "OperatingCashFlow";
    public const string CapexConcept = "Capex";
    public const string FreeCashFlowConcept = "FreeCashFlow";

    public static readonly IReadOnlyList<string> Concepts = [OperatingCashFlowConcept, CapexConcept];

    private const int MaxQuarters = FiscalDurations.MaxQuarters;
    private const int PriorYtdToleranceDays = 20;

    public static bool IsCashFlowConcept(string concept) => Concepts.Contains(concept);

    /// <summary>
    /// One fact per discrete period, newest first: quarters labelled Q1-Q4 (derived from year-to-date
    /// facts where the filer reports only those) and full years labelled FY. Facts without a
    /// <see cref="FundamentalFact.PeriodStart"/> cannot be placed in a year and are ignored.
    /// </summary>
    public static IReadOnlyList<FundamentalFact> DiscretePeriods(IEnumerable<FundamentalFact> facts)
    {
        // One fact per (start, end): amended forms win, then the latest filing, then the last read. A later
        // filing repeats the period as a prior-year comparative under its own fiscal year, so the label comes
        // from the earliest filing that reported the period.
        var durations = facts
            .Where(f => f.PeriodStart is not null && f.PeriodStart < f.PeriodEnd)
            .GroupBy(f => (f.PeriodStart, f.PeriodEnd))
            .Select(g => g
                .OrderBy(f => f.Form.EndsWith("/A", StringComparison.OrdinalIgnoreCase))
                .ThenBy(f => f.FiscalYear ?? int.MinValue)
                .Last() with { FiscalYear = g.Min(f => f.FiscalYear) })
            .ToList();

        // Amazon files trailing-twelve-month figures beside the quarter in its 10-Qs.
        durations.RemoveAll(f => FiscalDurations.QuartersIn(f) == MaxQuarters && FiscalDurations.IsInterimForm(f.Form));

        var yearStarts = FiscalDurations.YearStarts(durations);

        var result = new List<FundamentalFact>();
        foreach (var fact in durations)
        {
            var quarters = FiscalDurations.QuartersIn(fact);
            if (quarters is null)
            {
                continue;
            }

            if (quarters == 1)
            {
                // A three-month figure is Q1 only when it starts the fiscal year; filers that also report the
                // discrete later quarters (Amazon's 10-Qs) would otherwise label every quarter Q1.
                if (FiscalDurations.QuarterLabel(fact, yearStarts) is { } label)
                {
                    result.Add(fact with { FiscalPeriod = label });
                }

                continue;
            }

            if (quarters == MaxQuarters)
            {
                result.Add(fact with { FiscalPeriod = FundamentalMath.FiscalYearPeriod });
                if (DerivedQuarter(fact, durations, MaxQuarters) is { } q4)
                {
                    result.Add(q4);
                }

                continue;
            }

            var discrete = DerivedQuarter(fact, durations, quarters.Value);
            if (discrete is not null)
            {
                result.Add(discrete);
            }
        }

        return result
            .GroupBy(f => (f.PeriodStart, f.PeriodEnd, f.FiscalPeriod))
            .Select(g => g.First())
            .OrderByDescending(f => f.PeriodEnd)
            .ThenBy(f => f.FiscalPeriod, StringComparer.Ordinal)
            .ToList();
    }

    // The discrete quarter ending at `fact.PeriodEnd` whose year-to-date length is `quarters` (2-4) quarters:
    // the fact less the same-year YTD one quarter shorter.
    private static FundamentalFact? DerivedQuarter(
        FundamentalFact fact, IReadOnlyList<FundamentalFact> durations, int quarters)
    {
        var priorEnd = fact.PeriodEnd.AddMonths(-3);
        var prior = durations
            .Where(d => d.PeriodStart == fact.PeriodStart
                        && string.Equals(d.Unit, fact.Unit, StringComparison.Ordinal)
                        && Math.Abs(d.PeriodEnd.DayNumber - priorEnd.DayNumber) <= PriorYtdToleranceDays
                        && FiscalDurations.QuartersIn(d) == quarters - 1)
            .OrderBy(d => Math.Abs(d.PeriodEnd.DayNumber - priorEnd.DayNumber))
            .FirstOrDefault();
        if (prior is null)
        {
            return null;
        }

        return fact with
        {
            Value = fact.Value - prior.Value,
            PeriodStart = prior.PeriodEnd.AddDays(1),
            FiscalPeriod = $"Q{quarters}",
            Label = $"{fact.Label} (discrete quarter: year-to-date less prior year-to-date)",
        };
    }
}

/// <summary>Free cash flow, return on equity and return on invested capital derived from the chain's facts (#1376).</summary>
public static class DerivedFundamentalsMath
{
    public const string IncomeTaxExpenseConcept = "IncomeTaxExpense";
    public const string PretaxIncomeConcept = "PretaxIncome";
    public const string LongTermDebtConcept = "LongTermDebt";
    public const string CurrentDebtConcept = "CurrentDebt";
    public const string CurrentLongTermDebtConcept = "CurrentLongTermDebt";
    public const string ShortTermDebtConcept = "ShortTermDebt";
    public const string CommercialPaperConcept = "CommercialPaper";
    public const string NotesPayableCurrentConcept = "NotesPayableCurrent";
    public const string TotalDebtConcept = "TotalDebt";
    public const string CashConcept = "CashAndEquivalents";

    /// <summary>
    /// An effective rate above this, higher than ordinary corporate rates, is measured on operating income when pre-tax
    /// income is lower. It matches <c>ValuationOptions.HighTaxRate</c>, the DCF's own threshold, so the two tools agree
    /// on which rates are high.
    /// </summary>
    public const decimal HighTaxRate = 0.40m;

    private const int YearEarlierToleranceDays = 45;
    private const string LongTermOnlyCaveat = "short-term debt not reported; debt is the long-term line only";

    public static IReadOnlyList<FreeCashFlowPeriod> FreeCashFlow(
        IReadOnlyList<FundamentalFact> facts, int quarters, int years)
    {
        var quarterly = BuildBasis(facts, FundamentalsBasis.Quarterly, isAnnual: false).Take(quarters);
        var annual = BuildBasis(facts, FundamentalsBasis.Annual, isAnnual: true).Take(years);
        return quarterly.Concat(annual).ToList();
    }

    public static IReadOnlyList<ReturnOnEquityPeriod> ReturnOnEquity(IReadOnlyList<FundamentalFact> facts, int years)
    {
        var income = Annual(facts, "NetIncome");
        var equity = Annual(facts, "StockholdersEquity");
        return income.Keys.Union(equity.Keys)
            .OrderByDescending(end => end)
            .Take(years)
            .Select(end =>
            {
                income.TryGetValue(end, out var ni);
                equity.TryGetValue(end, out var eq);
                int? fy = end.Year;
                if (ni is null || eq is null)
                {
                    return new ReturnOnEquityPeriod(
                        end, fy, ni?.Value, eq?.Value, null,
                        ni is null ? "net income not reported for the year" : "stockholders' equity not reported for the year");
                }

                if (eq.Value <= 0)
                {
                    return new ReturnOnEquityPeriod(end, fy, ni.Value, eq.Value, null, "stockholders' equity is not positive");
                }

                return new ReturnOnEquityPeriod(end, fy, ni.Value, eq.Value, ni.Value / eq.Value, null);
            })
            .ToList();
    }

    public static IReadOnlyList<ReturnOnInvestedCapitalPeriod> ReturnOnInvestedCapital(
        IReadOnlyList<FundamentalFact> facts, int years)
    {
        var operating = Annual(facts, "OperatingIncome");
        var equity = Annual(facts, "StockholdersEquity");
        var inputs = new RoicInputs(
            Annual(facts, IncomeTaxExpenseConcept), Annual(facts, PretaxIncomeConcept), Annual(facts, LongTermDebtConcept),
            Annual(facts, CurrentDebtConcept), Annual(facts, CurrentLongTermDebtConcept), Annual(facts, ShortTermDebtConcept),
            Annual(facts, CommercialPaperConcept), Annual(facts, NotesPayableCurrentConcept),
            Annual(facts, TotalDebtConcept), Annual(facts, CashConcept));

        // One row per fiscal year the operating result or the balance sheet speaks for.
        return operating.Keys.Union(equity.Keys)
            .OrderByDescending(end => end)
            .Take(years)
            .Select(end => RoicFor(
                end,
                operating.GetValueOrDefault(end),
                equity.GetValueOrDefault(end),
                inputs))
            .ToList();
    }

    // Debt: the filer's total borrowings when it tags one, else the long-term line plus its current
    // borrowings (the filer's current-debt total, or the current portion of long-term debt plus short-term
    // borrowings). A filer with no debt line reports none, which is not read as "no debt".
    // Short-term borrowings: the filer's total when tagged, else the one component line it reported. Commercial
    // paper and notes payable together without a total may overlap or be separate, so debt is not determinable.
    private static (FundamentalFact[] Facts, bool Undeterminable, bool LongTermOnly) DebtAt(DateOnly end, RoicInputs inputs)
    {
        var total = inputs.TotalDebt.GetValueOrDefault(end);
        var longTerm = inputs.LongTermDebt.GetValueOrDefault(end);
        var shortTermTotal = inputs.ShortTermDebt.GetValueOrDefault(end);
        var commercialPaper = inputs.CommercialPaper.GetValueOrDefault(end);
        var notesPayable = inputs.NotesPayable.GetValueOrDefault(end);
        var shortTermSplit = inputs.CurrentDebt.GetValueOrDefault(end) is null && shortTermTotal is null
            && commercialPaper is not null && notesPayable is not null;
        var shortTerm = shortTermTotal ?? commercialPaper ?? notesPayable;
        FundamentalFact[] current = inputs.CurrentDebt.GetValueOrDefault(end) is { } currentTotal
            ? [currentTotal]
            : new[] { inputs.CurrentLongTermDebt.GetValueOrDefault(end), shortTerm }.OfType<FundamentalFact>().ToArray();
        var undeterminable = total is null && longTerm is not null && shortTermSplit;
        FundamentalFact[] facts = total is not null ? [total] : longTerm is not null && !undeterminable ? [longTerm, .. current] : [];
        return (facts, undeterminable, total is null && longTerm is not null && current.Length == 0);
    }

    /// <summary>
    /// The newest fiscal year's annual balance sheet, for a reader whose own source has no debt or cash (the DCF's
    /// equity bridge when Yahoo carries none). Debt is read as the return on invested capital reads it, so one filer
    /// has one debt figure in both. Null when that newest year lacks cash or a determinable debt, or reports them in
    /// two units: an older year is never used, since its debt would not be today's, and nothing is read as zero. All
    /// amounts are in <see cref="BalanceSheetDebtAndCash.Unit"/>. <see cref="BalanceSheetDebtAndCash.LongTermOnly"/> marks a debt
    /// that has no current-borrowings line behind it.
    /// </summary>
    public static BalanceSheetDebtAndCash? LatestAnnualDebtAndCash(IReadOnlyList<FundamentalFact> facts)
    {
        var inputs = new RoicInputs(
            Annual(facts, IncomeTaxExpenseConcept), Annual(facts, PretaxIncomeConcept), Annual(facts, LongTermDebtConcept),
            Annual(facts, CurrentDebtConcept), Annual(facts, CurrentLongTermDebtConcept), Annual(facts, ShortTermDebtConcept),
            Annual(facts, CommercialPaperConcept), Annual(facts, NotesPayableCurrentConcept),
            Annual(facts, TotalDebtConcept), Annual(facts, CashConcept));
        if (inputs.Cash.Count == 0)
        {
            return null;
        }

        var end = inputs.Cash.Keys.Max();
        var (debtFacts, _, longTermOnly) = DebtAt(end, inputs);
        var cash = inputs.Cash[end];
        var units = debtFacts.Select(f => f.Unit).Append(cash.Unit).Distinct(StringComparer.Ordinal).ToList();
        return debtFacts.Length > 0 && units.Count == 1
            ? new BalanceSheetDebtAndCash(end, debtFacts.Sum(f => f.Value), cash.Value, units[0], longTermOnly)
            : null;
    }

    private sealed record RoicInputs(
        Dictionary<DateOnly, FundamentalFact> Tax,
        Dictionary<DateOnly, FundamentalFact> Pretax,
        Dictionary<DateOnly, FundamentalFact> LongTermDebt,
        Dictionary<DateOnly, FundamentalFact> CurrentDebt,
        Dictionary<DateOnly, FundamentalFact> CurrentLongTermDebt,
        Dictionary<DateOnly, FundamentalFact> ShortTermDebt,
        Dictionary<DateOnly, FundamentalFact> CommercialPaper,
        Dictionary<DateOnly, FundamentalFact> NotesPayable,
        Dictionary<DateOnly, FundamentalFact> TotalDebt,
        Dictionary<DateOnly, FundamentalFact> Cash);

    private static ReturnOnInvestedCapitalPeriod RoicFor(
        DateOnly end, FundamentalFact? operatingIncome, FundamentalFact? equity, RoicInputs inputs)
    {
        var tax = inputs.Tax.GetValueOrDefault(end);
        var pretax = inputs.Pretax.GetValueOrDefault(end);
        var cash = inputs.Cash.GetValueOrDefault(end);
        var (debtFacts, debtUndeterminable, longTermOnly) = DebtAt(end, inputs);
        decimal? debt = debtFacts.Length > 0 ? debtFacts.Sum(f => f.Value) : null;

        var present = new[] { operatingIncome, tax, pretax, equity, cash }.OfType<FundamentalFact>().Concat(debtFacts).ToList();
        var units = present.Select(f => f.Unit).Distinct(StringComparer.Ordinal).ToList();

        ReturnOnInvestedCapitalPeriod Row(string? reason, decimal? rate = null, decimal? nopat = null, decimal? capital = null, decimal? roic = null)
            => new(end, end.Year, units.Count == 1 ? units[0] : null, operatingIncome?.Value, rate, nopat, debt,
                equity?.Value, cash?.Value, capital, roic, reason);

        if (debtUndeterminable)
        {
            return Row("short-term debt is split across notes payable and commercial paper with no total, so debt is not determinable");
        }

        var missing = new[]
        {
            (operatingIncome is null, "operating income"), (tax is null, "income tax expense"), (pretax is null, "pre-tax income"),
            (equity is null, "stockholders' equity"), (cash is null, "cash and cash equivalents"), (debt is null, "debt"),
        }.Where(m => m.Item1).Select(m => m.Item2).ToList();
        if (missing.Count > 0)
        {
            return Row($"{string.Join(", ", missing)} not reported for the year (nothing assumed zero)");
        }

        if (units.Count > 1)
        {
            return Row("inputs are reported in different units");
        }

        if (pretax!.Value <= 0)
        {
            return Row("pre-tax income is not positive, so the year has no meaningful tax rate");
        }

        var (rate, rateCaveat) = TaxRate(tax!.Value, pretax.Value, operatingIncome!.Value);
        var nopat = operatingIncome.Value * (1 - rate);
        var capital = debt!.Value + equity!.Value - cash!.Value;
        var caveat = string.Join("; ", new[] { longTermOnly ? LongTermOnlyCaveat : null, rateCaveat }.OfType<string>());
        return capital <= 0
            ? Row("invested capital (debt + equity - cash) is not positive", rate, nopat, capital)
            : Row(caveat.Length > 0 ? caveat : null, rate, nopat, capital, nopat / capital);
    }

    // Income tax over pre-tax income, bounded to 0-100%. A charge the tax does not deduct, such as an investment written
    // off, cuts pre-tax income but not the tax, so the rate rises; applied to an operating income above pre-tax income,
    // it then takes more tax than the year's whole charge. So a rate above HighTaxRate on a pre-tax income below
    // operating income is measured on operating income, which takes exactly the year's tax. December 2026: BP's 2022
    // tax of 16,762 million over 15,405 million of pre-tax income read 109%, bounded to 100%, so 18,039 million of
    // operating income left no NOPAT; over operating income it reads 93%. At or below the threshold the rate stays on
    // pre-tax income, which keeps the tax saved on interest out of NOPAT. A high rate on a pre-tax income at or above
    // operating income is a heavy tax regime, kept as reported (Equinor's 63-80%).
    private static (decimal Rate, string? Caveat) TaxRate(decimal tax, decimal pretax, decimal operatingIncome)
    {
        var rate = tax / pretax;
        if (rate <= HighTaxRate || operatingIncome <= pretax)
        {
            return (Math.Clamp(rate, 0m, 1m), null);
        }

        return (
            Math.Clamp(tax / operatingIncome, 0m, 1m),
            string.Create(
                CultureInfo.InvariantCulture,
                $"tax rate measured on operating income: income tax is {rate * 100m:0.0}% of the lower pre-tax income, above {HighTaxRate * 100m:0}%"));
    }

    private static Dictionary<DateOnly, FundamentalFact> Annual(IReadOnlyList<FundamentalFact> facts, string concept)
        => FundamentalMath.SelectPeriods(facts, concept, ThesisPeriodType.Annual)
            .ToDictionary(f => f.PeriodEnd);

    private static List<FreeCashFlowPeriod> BuildBasis(IReadOnlyList<FundamentalFact> facts, string basis, bool isAnnual)
    {
        bool InBasis(FundamentalFact f)
            => string.Equals(f.FiscalPeriod, FundamentalMath.FiscalYearPeriod, StringComparison.OrdinalIgnoreCase) == isAnnual;

        Dictionary<(DateOnly, string?), FundamentalFact> Index(string concept)
            => facts
                .Where(f => f.Concept == concept && InBasis(f))
                .GroupBy(f => (f.PeriodEnd, f.FiscalPeriod))
                .ToDictionary(g => g.Key, g => g.First());

        var ocf = Index(CashFlowMath.OperatingCashFlowConcept);
        var capex = Index(CashFlowMath.CapexConcept);

        var raw = ocf.Keys.Union(capex.Keys)
            .OrderByDescending(k => k.Item1)
            .Select(key =>
            {
                ocf.TryGetValue(key, out var o);
                capex.TryGetValue(key, out var c);
                var source = o ?? c!;
                if (o is null || c is null)
                {
                    var reason = o is null
                        ? "operating cash flow not reported for the period"
                        : "capex not reported for the period (not assumed zero)";
                    return new FreeCashFlowPeriod(
                        basis, key.Item1, key.Item2, source.FiscalYear, source.Unit, o?.Value, c?.Value, null, null, reason);
                }

                if (!string.Equals(o.Unit, c.Unit, StringComparison.Ordinal))
                {
                    return new FreeCashFlowPeriod(
                        basis, key.Item1, key.Item2, o.FiscalYear, o.Unit, o.Value, c.Value, null, null,
                        "operating cash flow and capex are reported in different units");
                }

                return new FreeCashFlowPeriod(
                    basis, key.Item1, key.Item2, o.FiscalYear, o.Unit, o.Value, c.Value, o.Value - c.Value, null, null);
            })
            .ToList();

        return raw
            .Select(p =>
            {
                var (change, reason) = Yoy(p, raw);
                return p with { YoyChange = change, YoyReason = reason };
            })
            .ToList();
    }

    private static (decimal? Change, string? Reason) Yoy(FreeCashFlowPeriod current, IReadOnlyList<FreeCashFlowPeriod> all)
    {
        if (current.FreeCashFlow is not { } now)
        {
            return (null, null);
        }

        var target = current.PeriodEnd.AddYears(-1);
        var prior = all
            .Where(p => p.FreeCashFlow is not null
                        && p.PeriodEnd < current.PeriodEnd
                        && Math.Abs(p.PeriodEnd.DayNumber - target.DayNumber) <= YearEarlierToleranceDays)
            .OrderBy(p => Math.Abs(p.PeriodEnd.DayNumber - target.DayNumber))
            .FirstOrDefault();
        if (prior?.FreeCashFlow is not { } before)
        {
            return (null, "no free cash flow for the same period a year earlier in the history read (it may fall outside the facts the source provides)");
        }

        return before == 0
            ? (null, "free cash flow a year earlier was zero")
            : ((now - before) / Math.Abs(before), null);
    }
}

/// <summary>One fiscal year-end's debt and cash from a filer's own balance sheet, both in <see cref="Unit"/>.</summary>
public sealed record BalanceSheetDebtAndCash(DateOnly PeriodEnd, decimal Debt, decimal Cash, string Unit, bool LongTermOnly);
