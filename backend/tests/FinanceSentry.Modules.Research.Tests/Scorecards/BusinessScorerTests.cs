namespace FinanceSentry.Modules.Research.Tests.Scorecards;

using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FluentAssertions;
using Xunit;

/// <summary>
/// The Business reading of verdict rules v3 (FIS-77 plan): five checks over three fiscal years, each 0 to 100; the average
/// of the readable ones; unread under three; a failed Strength check or cash burn with no profit holds it below 50; a check
/// that does not fit a bank or insurer is left out and named, never scored zero. Figures are in millions and follow
/// the shape of public annual filings.
/// </summary>
public sealed class BusinessScorerTests
{
    private static readonly VerdictOptions Options = new();

    // A large software company's three filings: operating margin 42-46%, cash margin above 20%, return on capital near 30%, net cash.
    private static readonly BusinessYear[] Compounder =
    [
        new(new DateOnly(2025, 6, 30), 281724m, 128528m, 136162m, 64551m, 0.30m, 0.33m, -50000m, 160000m, 2400m, 7465m),
        new(new DateOnly(2024, 6, 30), 245122m, 109433m, 118548m, 44477m, 0.31m, 0.36m, -40000m, 140000m, 2200m, 7469m),
        new(new DateOnly(2023, 6, 30), 211915m, 88523m, 87582m, 28107m, 0.29m, 0.35m, -30000m, 115000m, 1900m, 7472m),
    ];

    [Fact]
    public void ACompounder_ScoresAllFiveChecks_WithNoCap()
    {
        var reading = BusinessScorer.Score(Inputs(Compounder, revenueYoy: 0.15m, epsYoy: 0.16m, grossMargin: 0.69m, grossTrend: 0m), Options);

        reading.Score.Should().BeGreaterThanOrEqualTo(Options.StrongBuyBusinessAtLeast);
        reading.CapReason.Should().BeNull();
        reading.Checks.Select(c => c.Id).Should().Equal(BusinessCheckIds.All);
        reading.Checks.Should().OnlyContain(c => c.State == BusinessCheckState.Scored);
        reading.YearsRead.Should().Be(3);
    }

    [Fact]
    public void ReturnOnCapital_ScoresOneHundred_AtTheTopOfItsScale()
    {
        var check = Check(BusinessScorer.Score(Inputs(Compounder), Options), BusinessCheckIds.Return);

        check.Score.Should().Be(100);
        check.Inputs["return_on_invested_capital_pct"].Should().Be("30");
    }

    [Fact]
    public void Growth_ReadsTheThreeYearCagrOfRevenue()
    {
        // 211,915 to 281,724 over two fiscal years is 15.3% a year, between the 10% anchor (75) and the 20% anchor (100);
        // the 15% revenue and 16% EPS readings land on the same stretch, so the three score 88.25, 87.5 and 90 and average 89.
        var check = Check(
            BusinessScorer.Score(Inputs(Compounder, revenueYoy: 0.15m, epsYoy: 0.16m), Options), BusinessCheckIds.Growth);

        check.Inputs["revenue_cagr_pct"].Should().StartWith("15.3");
        check.Score.Should().Be(89);
    }

    [Fact]
    public void Dilution_ReadsTheChangeOfTheDilutedShareCount()
    {
        var check = Check(BusinessScorer.Score(Inputs(Compounder), Options), BusinessCheckIds.Dilution);

        // 7,472 to 7,465 over two years is a fall of 0.05% a year: on the scale between 100 (-2%) and 80 (0%).
        check.Score.Should().Be(80);
    }

    [Fact]
    public void ADistressedCompany_FailsStrength_AndIsCappedBelowTheBuyBar()
    {
        // Net debt 6 times EBITDA and operating income that barely covers the interest: Strength fails.
        BusinessYear[] years =
        [
            new(new DateOnly(2025, 12, 31), 5000m, 450m, 600m, 200m, 0.12m, 0.20m, 3600m, 600m, 380m, 100m),
            new(new DateOnly(2024, 12, 31), 4800m, 430m, 560m, 190m, 0.12m, 0.20m, 3500m, 580m, 360m, 100m),
            new(new DateOnly(2023, 12, 31), 4600m, 420m, 540m, 180m, 0.11m, 0.19m, 3400m, 560m, 350m, 100m),
        ];

        var reading = BusinessScorer.Score(Inputs(years, revenueYoy: 0.04m, epsYoy: 0.05m), Options);

        Check(reading, BusinessCheckIds.Strength).Failed.Should().BeTrue();
        reading.CapReason.Should().Be(BusinessScorer.StrengthFailedCap);
        reading.Score.Should().BeLessThan(Options.BuyBusinessAtLeast);
    }

    [Fact]
    public void CashBurnWithNoProfit_CapsBusinessBelowTheBuyBar()
    {
        // A growing company that loses money and burns cash, with no debt: every other check is fine.
        BusinessYear[] years =
        [
            new(new DateOnly(2025, 12, 31), 900m, -150m, -90m, 60m, 0.40m, 0.40m, -500m, -100m, 0m, 100m),
            new(new DateOnly(2024, 12, 31), 600m, -120m, -70m, 50m, 0.40m, 0.40m, -450m, -80m, 0m, 100m),
            new(new DateOnly(2023, 12, 31), 400m, -100m, -60m, 40m, 0.40m, 0.40m, -400m, -60m, 0m, 100m),
        ];

        var reading = BusinessScorer.Score(Inputs(years, revenueYoy: 0.5m, epsYoy: 0.4m), Options);

        reading.CapReason.Should().Be(BusinessScorer.CashBurnCap);
        reading.Score.Should().Be(Options.CappedBusinessMax);
    }

    [Fact]
    public void ABank_LeavesOutProfitAndStrength_NamedAndNeverScoredZero()
    {
        // Return on equity stands in for return on invested capital; a bank's debt is its raw material.
        BusinessYear[] years =
        [
            new(new DateOnly(2025, 12, 31), 158000m, null, null, null, null, 0.17m, null, null, null, 2870m),
            new(new DateOnly(2024, 12, 31), 158000m, null, null, null, null, 0.16m, null, null, null, 2900m),
            new(new DateOnly(2023, 12, 31), 128000m, null, null, null, null, 0.13m, null, null, null, 2950m),
        ];

        var reading = BusinessScorer.Score(Inputs(years, isFinancial: true, revenueYoy: 0.05m, epsYoy: 0.07m), Options);

        reading.Score.Should().NotBeNull();
        Check(reading, BusinessCheckIds.Profit).State.Should().Be(BusinessCheckState.LeftOut);
        Check(reading, BusinessCheckIds.Profit).Score.Should().BeNull();
        Check(reading, BusinessCheckIds.Strength).State.Should().Be(BusinessCheckState.LeftOut);
        Check(reading, BusinessCheckIds.Strength).Detail.Should().Contain("bank or insurer");
        Check(reading, BusinessCheckIds.Return).Inputs.Should().ContainKey("return_on_equity_pct");
        reading.Checks.Count(c => c.State == BusinessCheckState.Scored).Should().Be(3);
    }

    [Fact]
    public void FewerThanThreeReadableChecks_LeavesBusinessUnread_WithoutScoringTheGapsZero()
    {
        // A newly listed company with one year of revenue and no share history: only Profit and Return can be read.
        BusinessYear[] years = [new(new DateOnly(2025, 12, 31), 800m, 80m, 90m, 30m, 0.12m, 0.15m, null, null, null, null)];

        var reading = BusinessScorer.Score(Inputs(years), Options);

        reading.Score.Should().BeNull();
        reading.UnreadReason.Should().Contain("only 2 of 5 checks could be scored; 3 are needed");
        Check(reading, BusinessCheckIds.Growth).State.Should().Be(BusinessCheckState.Unread);
        Check(reading, BusinessCheckIds.Growth).Score.Should().BeNull();
    }

    [Fact]
    public void NoFilingsAtAll_IsUnread()
    {
        BusinessScorer.Score(Inputs([]), Options).Score.Should().BeNull();
    }

    [Fact]
    public void TheBusinessScoreIsTheAverageOfTheScoredChecks()
    {
        var reading = BusinessScorer.Score(Inputs(Compounder, revenueYoy: 0.15m, epsYoy: 0.16m, grossMargin: 0.69m, grossTrend: 0m), Options);

        // Profit 88, Return 100, Growth 89, Strength 100 and Dilution 80 average 91.4.
        reading.Checks.Select(c => c.Score).Should().Equal(88, 100, 89, 100, 80);
        reading.Score.Should().Be(91);
    }

    [Fact]
    public void TheBarsComeFromOptions()
    {
        var strict = new VerdictOptions { MinBusinessChecks = 6 };

        BusinessScorer.Score(Inputs(Compounder), strict).Score.Should().BeNull();
    }

    private static BusinessInputs Inputs(
        IReadOnlyList<BusinessYear> years,
        bool isFinancial = false,
        decimal? revenueYoy = null,
        decimal? epsYoy = null,
        decimal? grossMargin = null,
        decimal? grossTrend = null) =>
        new(years, isFinancial, revenueYoy, epsYoy, grossMargin, grossTrend);

    private static BusinessCheck Check(BusinessReading reading, string id) => reading.Checks.Single(c => c.Id == id);

    [Fact]
    public void AScaleWithMoreScoresThanValuesIsMalformed()
    {
        var options = new VerdictOptions { Business = { OperatingMarginPct = new ScoreScale([0m, 10m, 20m], [0m, 50m, 100m, 100m]) } };

        options.MalformedScales().Should().Equal(nameof(BusinessThresholds.OperatingMarginPct));
    }

    [Fact]
    public void AScaleWhoseValuesDoNotRiseIsMalformed()
    {
        var options = new VerdictOptions { Business = { RevenueGrowthPct = new ScoreScale([0m, 10m, 10m], [0m, 50m, 100m]) } };

        options.MalformedScales().Should().Equal(nameof(BusinessThresholds.RevenueGrowthPct));
    }

    [Fact]
    public void TheDefaultScalesAreAllWellFormed()
    {
        new VerdictOptions().MalformedScales().Should().BeEmpty();
    }
}
