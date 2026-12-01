namespace FinanceSentry.Modules.Research.Tests.Unit;

using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FluentAssertions;
using Xunit;

/// <summary>
/// #1571 (bug 1): revenue has no fiscal Q4 of its own — a 10-K reports the year, the 10-Qs report Q1-Q3 —
/// so the quarterly revenue series skipped it, <c>revenue_yoy</c> paired non-adjacent quarters and some
/// symbols stayed unmonitorable. Capex and operating cash flow already derive their fourth quarter
/// (<see cref="CashFlowMath.DiscretePeriods"/>: the year less the year-to-date figure before it); revenue
/// derives the same way, from the year less the quarters the filer reported inside it — the year-to-date
/// facts are collapsed away upstream (one fact per period end), so the reported quarters are what is left.
///
/// Numbers are DUOL's real EDGAR revenue (<c>Unit/Fixtures/Edgar</c>, captured 2026-10-07):
/// FY2025 1,037,589,000 less Q1-Q3 (230,743,000 + 252,265,000 + 271,713,000) = Q4 282,868,000.
/// </summary>
public sealed class DerivedQuarterRevenueTests
{
    private static readonly string Revenue = FundamentalMath.RevenueConcept;

    private static FundamentalFact Quarter(
        string end, decimal value, string fiscalPeriod, int fiscalYear, string unit = "USD", string ticker = "DUOL")
        => new(ticker, Revenue, "Revenues", unit, value, DateOnly.Parse(end), fiscalPeriod, fiscalYear, "10-Q");

    private static FundamentalFact Year(
        string end, decimal value, int fiscalYear, string unit = "USD", string ticker = "DUOL")
        => new(ticker, Revenue, "Revenues", unit, value, DateOnly.Parse(end), FundamentalMath.FiscalYearPeriod, fiscalYear, "10-K");

    private static IReadOnlyList<FundamentalFact> Duol2025() =>
    [
        Year("2025-12-31", 1_037_589_000m, 2025),
        Quarter("2025-09-30", 271_713_000m, "Q3", 2025),
        Quarter("2025-06-30", 252_265_000m, "Q2", 2025),
        Quarter("2025-03-31", 230_743_000m, "Q1", 2025),
    ];

    private static IEnumerable<(string End, string? FiscalPeriod, decimal Value)> Shape(
        IReadOnlyList<FundamentalFact> facts)
        => facts.Select(f => (f.PeriodEnd.ToString("yyyy-MM-dd"), f.FiscalPeriod, f.Value));

    [Fact]
    public void QuarterlyRevenue_DerivesTheFiscalFourthQuarter_FromTheYearLessItsReportedQuarters()
    {
        var periods = FundamentalMath.SelectPeriods(Duol2025(), Revenue, ThesisPeriodType.Quarter);

        Shape(periods).Should().Equal(
            ("2025-12-31", "Q4", 282_868_000m),
            ("2025-09-30", "Q3", 271_713_000m),
            ("2025-06-30", "Q2", 252_265_000m),
            ("2025-03-31", "Q1", 230_743_000m));
    }

    [Fact]
    public void TheDerivedFourthQuarter_CarriesTheYearsFiscalLabellingAndSaysItIsDerived()
    {
        var derived = FundamentalMath.SelectPeriods(Duol2025(), Revenue, ThesisPeriodType.Quarter)[0];

        // FundamentalMath.Label is what a verdict reports as the period, so the fiscal year and period must
        // be the year's own: a break naming "2025Q3" when it measured the fourth quarter is a wrong report.
        FundamentalMath.Label(derived).Should().Be("2025Q4");
        derived.Unit.Should().Be("USD");
        derived.Label.Should().Contain("derived", "a figure the filer never tagged must not read as reported");
    }

    [Fact]
    public void QuarterlyRevenue_KeepsTheFilersOwnFourthQuarter_InsteadOfDerivingOne()
    {
        // A filer that tags a discrete Q4 (its own figure wins, as with a reported gross profit).
        var facts = Duol2025().Append(Quarter("2025-12-31", 282_000_000m, "Q4", 2025)).ToList();

        var periods = FundamentalMath.SelectPeriods(facts, Revenue, ThesisPeriodType.Quarter);

        periods.Should().ContainSingle(f => f.PeriodEnd == new DateOnly(2025, 12, 31))
            .Which.Value.Should().Be(282_000_000m);
    }

    [Fact]
    public void QuarterlyRevenue_DerivesNothing_WhenAQuarterOfTheYearIsMissing()
    {
        // Q2 absent: the remainder is two quarters wide, not one. Never zero-filled, never guessed.
        var facts = Duol2025().Where(f => f.FiscalPeriod != "Q2").ToList();

        var periods = FundamentalMath.SelectPeriods(facts, Revenue, ThesisPeriodType.Quarter);

        Shape(periods).Should().Equal(
            ("2025-09-30", "Q3", 271_713_000m),
            ("2025-03-31", "Q1", 230_743_000m));
    }

    [Fact]
    public void QuarterlyRevenue_DerivesNothing_WhenTheYearAndItsQuartersAreInDifferentUnits()
    {
        var facts = Duol2025()
            .Select(f => f.FiscalPeriod == FundamentalMath.FiscalYearPeriod ? f : f with { Unit = "EUR" })
            .ToList();

        var periods = FundamentalMath.SelectPeriods(facts, Revenue, ThesisPeriodType.Quarter);

        periods.Should().NotContain(f => f.PeriodEnd == new DateOnly(2025, 12, 31));
    }

    [Fact]
    public void QuarterlyRevenue_DerivesTheFourthQuarterOfANonCalendarFiscalYear()
    {
        // MU's fiscal year ends in late August: the fourth quarter is the year less the three quarters
        // that ended inside it, whatever the calendar says.
        var facts = new List<FundamentalFact>
        {
            Year("2025-08-28", 40_000m, 2025, ticker: "MU"),
            Quarter("2025-05-29", 9_000m, "Q3", 2025, ticker: "MU"),
            Quarter("2025-02-27", 8_000m, "Q2", 2025, ticker: "MU"),
            Quarter("2024-11-28", 7_000m, "Q1", 2025, ticker: "MU"),
        };

        var periods = FundamentalMath.SelectPeriods(facts, Revenue, ThesisPeriodType.Quarter);

        periods[0].PeriodEnd.Should().Be(new DateOnly(2025, 8, 28));
        periods[0].FiscalPeriod.Should().Be("Q4");
        periods[0].Value.Should().Be(16_000m);
    }

    [Fact]
    public void AnnualRevenue_IsUnchanged_TheDerivedQuarterNeverEntersTheAnnualSeries()
    {
        var periods = FundamentalMath.SelectPeriods(Duol2025(), Revenue, ThesisPeriodType.Annual);

        Shape(periods).Should().Equal(("2025-12-31", "FY", 1_037_589_000m));
    }

    [Fact]
    public void QuarterlyRevenue_DerivesNothing_WithoutTheYear()
    {
        var facts = Duol2025().Where(f => f.FiscalPeriod != FundamentalMath.FiscalYearPeriod).ToList();

        var periods = FundamentalMath.SelectPeriods(facts, Revenue, ThesisPeriodType.Quarter);

        periods.Should().HaveCount(3).And.NotContain(f => f.FiscalPeriod == "Q4");
    }

    [Fact]
    public void ScannerRevenueYoy_StaysOnTheLatestReportedQuarter_WhenAYearEndFilingAddsADerivedFourthQuarter()
    {
        // The derived Q4 belongs to the thesis monitor; the opportunity scanner keeps comparing the latest
        // REPORTED quarter (Q3 2025: 271.7m vs 200m = +35.9%), never the derived Q4 (282.9m vs 250m).
        var facts = Duol2025().Concat(
        [
            Year("2024-12-31", 750_000_000m, 2024),
            Quarter("2024-09-30", 200_000_000m, "Q3", 2024),
            Quarter("2024-06-30", 180_000_000m, "Q2", 2024),
            Quarter("2024-03-31", 120_000_000m, "Q1", 2024),
        ]).ToList();

        FundamentalMath.LatestYoy(facts, Revenue, ThesisPeriodType.Quarter)
            .Should().BeApproximately(271_713_000m / 200_000_000m - 1m, 0.0001m);
        FundamentalsScorer.Evaluate(facts).RevenueYoy
            .Should().BeApproximately(271_713_000m / 200_000_000m - 1m, 0.0001m);
    }
}
