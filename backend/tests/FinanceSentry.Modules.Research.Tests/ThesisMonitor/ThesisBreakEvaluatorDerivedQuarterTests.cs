namespace FinanceSentry.Modules.Research.Tests.ThesisMonitor;

using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;
using FluentAssertions;
using Xunit;

/// <summary>
/// #1571 (bug 1), at the evaluator: with a fiscal Q4 derived for revenue, <c>revenue_yoy</c> compares the
/// same quarter a year apart and a multi-period window reads ADJACENT quarters. Before the fix the quarterly
/// series jumped from a 10-K's year straight back to Q3, so a two-period window measured Q1 and Q3 and
/// called them consecutive. Numbers are DUOL's real EDGAR revenue (Unit/Fixtures/Edgar, 2026-10-07);
/// the fourth quarters are derived: FY2025 1,037,589,000 - 754,721,000 = 282,868,000 and
/// FY2024 748,024,000 - 538,474,000 = 209,550,000, so Q4 2025 grew 34.99% on Q4 2024.
/// </summary>
public sealed class ThesisBreakEvaluatorDerivedQuarterTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static FundamentalFact Quarter(string end, decimal value, string fiscalPeriod, int fiscalYear)
        => new("DUOL", FundamentalMath.RevenueConcept, "Revenues", "USD", value, DateOnly.Parse(end), fiscalPeriod, fiscalYear, "10-Q");

    private static FundamentalFact Year(string end, decimal value, int fiscalYear)
        => new("DUOL", FundamentalMath.RevenueConcept, "Revenues", "USD", value, DateOnly.Parse(end), FundamentalMath.FiscalYearPeriod, fiscalYear, "10-K");

    // What the fundamentals chain hands the monitor for revenue: one fact per period end — the quarters the
    // 10-Qs report, plus the 10-K's year. No fourth quarter is tagged anywhere.
    private static List<FundamentalFact> TwoYearsOfRevenue() =>
    [
        Quarter("2026-03-31", 291_967_000m, "Q1", 2026),
        Year("2025-12-31", 1_037_589_000m, 2025),
        Quarter("2025-09-30", 271_713_000m, "Q3", 2025),
        Quarter("2025-06-30", 252_265_000m, "Q2", 2025),
        Quarter("2025-03-31", 230_743_000m, "Q1", 2025),
        Year("2024-12-31", 748_024_000m, 2024),
        Quarter("2024-09-30", 192_594_000m, "Q3", 2024),
        Quarter("2024-06-30", 178_327_000m, "Q2", 2024),
        Quarter("2024-03-31", 167_553_000m, "Q1", 2024),
    ];

    [Fact]
    public void RevenueYoy_OnAFiscalFourthQuarter_ComparesTheSameQuarterAYearApart()
    {
        var facts = TwoYearsOfRevenue().Where(f => f.PeriodEnd.Year < 2026).ToList();
        var trigger = new ThesisInvalidationTrigger(
            ThesisMetric.RevenueYoy, ThesisTriggerDirection.LessThan, 0.40m, ConsecutivePeriods: 1);

        var breached = ThesisBreakEvaluator.Evaluate(trigger, CreatedAt, facts, [])
            .Should().BeOfType<TriggerVerdict.Breached>().Subject;

        breached.Periods.Should().Equal("2025Q4");
        breached.ObservedValues[0].Should().BeApproximately(0.3499m, 0.0001m);
    }

    [Fact]
    public void RevenueYoy_TwoConsecutivePeriods_ReadsAdjacentQuarters_WithoutSkippingTheFiscalFourthQuarter()
    {
        var trigger = new ThesisInvalidationTrigger(
            ThesisMetric.RevenueYoy, ThesisTriggerDirection.LessThan, 0.40m, ConsecutivePeriods: 2);

        var breached = ThesisBreakEvaluator.Evaluate(trigger, CreatedAt, TwoYearsOfRevenue(), [])
            .Should().BeOfType<TriggerVerdict.Breached>().Subject;

        breached.Periods.Should().Equal("2026Q1", "2025Q4");
        breached.ObservedValues[0].Should().BeApproximately(0.2654m, 0.0001m);
        breached.ObservedValues[1].Should().BeApproximately(0.3499m, 0.0001m);
    }

    [Fact]
    public void RevenueYoy_NeverPairsTheDerivedQuarterWithAnAnnualFigure()
    {
        // One year of data only: the derived 2025Q4 has no quarter a year before it, so there is nothing to
        // compare. Pairing it with the 10-K's own year (four times the period) would read as a collapse.
        var facts = TwoYearsOfRevenue().Where(f => f.PeriodEnd.Year == 2025).ToList();
        var trigger = new ThesisInvalidationTrigger(
            ThesisMetric.RevenueYoy, ThesisTriggerDirection.LessThan, 0m, ConsecutivePeriods: 1);

        var verdict = ThesisBreakEvaluator.Evaluate(trigger, CreatedAt, facts, []);

        verdict.Should().BeOfType<TriggerVerdict.NonEvaluable>()
            .Which.Reason.Should().Be(NonEvaluableReason.InsufficientPeriods);
    }

    [Fact]
    public void RevenueYoy_WhenTheSkippedFourthQuarterCannotBeDerived_IsNotEvaluable_NotAPairOfNonAdjacentQuarters()
    {
        // FY2024 is missing, so Q4 2024 cannot be derived and Q4 2025 has no prior-year pair. Dropping it would
        // leave Q1 2026 next to Q3 2025 — two quarters apart — and read them as consecutive.
        var facts = TwoYearsOfRevenue().Where(f => f.PeriodEnd != DateOnly.Parse("2024-12-31")).ToList();
        var trigger = new ThesisInvalidationTrigger(
            ThesisMetric.RevenueYoy, ThesisTriggerDirection.LessThan, 0.40m, ConsecutivePeriods: 2);

        ThesisBreakEvaluator.Evaluate(trigger, CreatedAt, facts, [])
            .Should().BeOfType<TriggerVerdict.NonEvaluable>()
            .Which.Reason.Should().Be(NonEvaluableReason.InsufficientPeriods);
    }

    [Fact]
    public void Revenue_RawQuarterlyWindow_ThatSkipsAQuarter_IsNotEvaluable()
    {
        var facts = new List<FundamentalFact>
        {
            Quarter("2026-03-31", 90m, "Q1", 2026),
            Quarter("2025-09-30", 80m, "Q3", 2025),
        };
        var trigger = new ThesisInvalidationTrigger(
            ThesisMetric.Revenue, ThesisTriggerDirection.LessThan, 100m, ConsecutivePeriods: 2);

        ThesisBreakEvaluator.Evaluate(trigger, CreatedAt, facts, [])
            .Should().BeOfType<TriggerVerdict.NonEvaluable>()
            .Which.Reason.Should().Be(NonEvaluableReason.InsufficientPeriods);
    }

    [Fact]
    public void GrossMargin_WhenAQuartersDenominatorIsMissing_IsNotEvaluable_NotAPairOfNonAdjacentQuarters()
    {
        FundamentalFact Fact(string concept, string end, decimal value, string fiscalPeriod)
            => new("MU", concept, concept, "USD", value, DateOnly.Parse(end), fiscalPeriod, 2026, "10-Q");

        var facts = new List<FundamentalFact>
        {
            Fact(FundamentalMath.GrossProfitConcept, "2026-06-30", 30m, "Q2"),
            Fact(FundamentalMath.RevenueConcept, "2026-06-30", 100m, "Q2"),
            Fact(FundamentalMath.GrossProfitConcept, "2026-03-31", 30m, "Q1"),
            Fact(FundamentalMath.GrossProfitConcept, "2025-12-31", 30m, "Q4"),
            Fact(FundamentalMath.RevenueConcept, "2025-12-31", 100m, "Q4"),
        };
        var trigger = new ThesisInvalidationTrigger(
            ThesisMetric.GrossMargin, ThesisTriggerDirection.LessThan, 0.35m, ConsecutivePeriods: 2);

        ThesisBreakEvaluator.Evaluate(trigger, CreatedAt, facts, [])
            .Should().BeOfType<TriggerVerdict.NonEvaluable>()
            .Which.Reason.Should().Be(NonEvaluableReason.InsufficientPeriods);
    }
}
