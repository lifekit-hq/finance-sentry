namespace FinanceSentry.Modules.Research.Tests.Opportunity;

using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FluentAssertions;
using Xunit;

public sealed class FundamentalsScorerTests
{
    private static FundamentalFact Fact(
        string concept, decimal value, int fiscalYear, string fiscalPeriod, DateOnly periodEnd)
        => new("MU", concept, concept, "USD", value, periodEnd, fiscalPeriod, fiscalYear, "10-Q");

    [Fact]
    public void Score_ReturnsNull_WhenNoFactsAtAll()
    {
        var (score, revenueYoy, marginLatest, marginTrend, epsYoy, reasons) =
            FundamentalsScorer.Score([]);

        score.Should().BeNull();
        revenueYoy.Should().BeNull();
        marginLatest.Should().BeNull();
        marginTrend.Should().BeNull();
        epsYoy.Should().BeNull();
        reasons.Should().Contain("no_fundamentals_data");
    }

    [Fact]
    public void Score_IsPartial_WhenOnlyRevenueIsAvailable()
    {
        var facts = new List<FundamentalFact>
        {
            Fact("Revenue", 120m, 2026, "Q2", new DateOnly(2026, 5, 31)),
            Fact("Revenue", 100m, 2025, "Q2", new DateOnly(2025, 5, 31)),
        };

        var (score, revenueYoy, marginLatest, marginTrend, epsYoy, reasons) =
            FundamentalsScorer.Score(facts);

        score.Should().NotBeNull();
        revenueYoy.Should().Be(0.2m);
        marginLatest.Should().BeNull();
        marginTrend.Should().BeNull();
        epsYoy.Should().BeNull();
        reasons.Should().Contain("gross_margin_not_evaluable");
        reasons.Should().Contain("eps_yoy_not_evaluable");
    }

    [Fact]
    public void Score_GuardsDivideByZero_ForZeroRevenueDenominator()
    {
        var facts = new List<FundamentalFact>
        {
            Fact("GrossProfit", 30m, 2026, "Q2", new DateOnly(2026, 5, 31)),
            Fact("Revenue", 0m, 2026, "Q2", new DateOnly(2026, 5, 31)),
        };

        var (_, _, marginLatest, _, _, reasons) = FundamentalsScorer.Score(facts);

        marginLatest.Should().BeNull();
        reasons.Should().Contain("gross_margin_not_evaluable");
    }

    [Fact]
    public void Score_DerivesGrossMargin_FromRevenueLessCostOfRevenue_WhenNoGrossProfitIsReported()
    {
        var facts = new List<FundamentalFact>
        {
            Fact("Revenue", 200m, 2026, "FY", new DateOnly(2026, 12, 31)),
            Fact("CostOfRevenue", 120m, 2026, "FY", new DateOnly(2026, 12, 31)),
            Fact("Revenue", 100m, 2025, "FY", new DateOnly(2025, 12, 31)),
            Fact("CostOfRevenue", 70m, 2025, "FY", new DateOnly(2025, 12, 31)),
        };

        var result = FundamentalsScorer.Evaluate(facts);

        result.GrossMarginLatest.Should().Be(0.4m);
        result.GrossMarginTrend.Should().Be(0.1m);
        result.NotEvaluableReasons.Should().NotContain("gross_margin_not_evaluable");
        result.NotEvaluableReasons.Should().NotContain("gross_margin_trend_not_evaluable");
    }

    [Fact]
    public void Score_PrefersReportedGrossProfit_OverTheDerivedFigure()
    {
        var facts = new List<FundamentalFact>
        {
            Fact("Revenue", 100m, 2026, "Q2", new DateOnly(2026, 5, 31)),
            Fact("CostOfRevenue", 40m, 2026, "Q2", new DateOnly(2026, 5, 31)),
            Fact("GrossProfit", 55m, 2026, "Q2", new DateOnly(2026, 5, 31)),
        };

        FundamentalsScorer.Evaluate(facts).GrossMarginLatest.Should().Be(0.55m);
    }

    [Fact]
    public void Score_DerivesOnlyTheMissingPeriods_AndNeverZeroFillsACostGap()
    {
        var facts = new List<FundamentalFact>
        {
            Fact("Revenue", 100m, 2026, "Q2", new DateOnly(2026, 5, 31)),
            Fact("Revenue", 100m, 2026, "Q1", new DateOnly(2026, 2, 28)),
            Fact("GrossProfit", 50m, 2026, "Q1", new DateOnly(2026, 2, 28)),
            Fact("Revenue", 100m, 2025, "Q4", new DateOnly(2025, 11, 30)),
            Fact("CostOfRevenue", 80m, 2025, "Q4", new DateOnly(2025, 11, 30)),
        };

        var periods = FundamentalMath.SelectPeriods(facts, "GrossProfit", ThesisPeriodType.Quarter);

        // Q2 has revenue but neither gross profit nor cost: absent, not a 100% margin.
        periods.Select(p => (p.PeriodEnd, p.Value)).Should().Equal(
            (new DateOnly(2026, 2, 28), 50m),
            (new DateOnly(2025, 11, 30), 20m));
        periods[1].Label.Should().Be(FundamentalMath.DerivedGrossProfitLabel);
    }

    [Fact]
    public void Score_DoesNotDeriveGrossMargin_WhenRevenueAndCostUnitsDiffer()
    {
        var facts = new List<FundamentalFact>
        {
            Fact("Revenue", 100m, 2026, "Q2", new DateOnly(2026, 5, 31)),
            Fact("CostOfRevenue", 40m, 2026, "Q2", new DateOnly(2026, 5, 31)) with { Unit = "EUR" },
        };

        FundamentalsScorer.Evaluate(facts).GrossMarginLatest.Should().BeNull();
    }

    [Fact]
    public void Score_IsDeterministic_ForIdenticalInputs()
    {
        // Five quarters of margins: the spec's 4-quarter trend window (FR-004) compares the
        // latest margin against the one a year earlier — margins[0] vs margins[4].
        var facts = new List<FundamentalFact>
        {
            Fact("Revenue", 120m, 2026, "Q2", new DateOnly(2026, 5, 31)),
            Fact("Revenue", 110m, 2026, "Q1", new DateOnly(2026, 2, 28)),
            Fact("Revenue", 105m, 2025, "Q4", new DateOnly(2025, 11, 30)),
            Fact("Revenue", 102m, 2025, "Q3", new DateOnly(2025, 8, 31)),
            Fact("Revenue", 100m, 2025, "Q2", new DateOnly(2025, 5, 31)),
            Fact("GrossProfit", 60m, 2026, "Q2", new DateOnly(2026, 5, 31)),
            Fact("GrossProfit", 45m, 2026, "Q1", new DateOnly(2026, 2, 28)),
            Fact("GrossProfit", 44m, 2025, "Q4", new DateOnly(2025, 11, 30)),
            Fact("GrossProfit", 43m, 2025, "Q3", new DateOnly(2025, 8, 31)),
            Fact("GrossProfit", 42m, 2025, "Q2", new DateOnly(2025, 5, 31)),
            Fact("DilutedEPS", 2.4m, 2026, "Q2", new DateOnly(2026, 5, 31)),
            Fact("DilutedEPS", 2.0m, 2025, "Q2", new DateOnly(2025, 5, 31)),
        };

        var run1 = FundamentalsScorer.Score(facts);
        var run2 = FundamentalsScorer.Score(facts);

        run1.Score.Should().Be(run2.Score);
        run1.Score.Should().NotBeNull();
        run1.GrossMarginTrend.Should().NotBeNull();
    }

    private static FundamentalFact Annual(string concept, decimal value, int fiscalYear)
        => new("ZIM", concept, concept, "USD", value, new DateOnly(fiscalYear, 12, 31), "FY", fiscalYear, "20-F");

    // F4: a 20-F filer's quarters come from a provider (empty Form) and are too few for a year-on-year EPS pair.
    private static FundamentalFact ProviderQuarter(string concept, decimal value, DateOnly periodEnd)
        => new("GRAB", concept, concept, "USD", value, periodEnd, "3M", null, string.Empty);

    [Fact]
    public void Evaluate_ProviderQuarters_FallBackToAnnualEps_WhenQuarterlyEpsCannotResolve()
    {
        var facts = new List<FundamentalFact>
        {
            ProviderQuarter("Revenue", 120m, new DateOnly(2026, 6, 30)),
            ProviderQuarter("Revenue", 100m, new DateOnly(2025, 6, 30)),
            ProviderQuarter("DilutedEPS", 0.02m, new DateOnly(2026, 6, 30)),
            Annual("DilutedEPS", 0.30m, 2025),
            Annual("DilutedEPS", 0.20m, 2024),
        };

        var result = FundamentalsScorer.Evaluate(facts);

        result.Basis.Should().Be(FundamentalsScorer.QuarterlyBasis);
        result.RevenueYoy.Should().Be(0.2m);
        result.EpsYoy.Should().Be(0.5m);
        result.EpsYoyBasis.Should().Be(FundamentalsScorer.EpsAnnualFallback);
        result.NotEvaluableReasons.Should().NotContain("eps_yoy_not_evaluable");
    }

    [Fact]
    public void Evaluate_ProviderQuarters_KeepQuarterlyEps_WhenItResolves()
    {
        var facts = new List<FundamentalFact>
        {
            ProviderQuarter("DilutedEPS", 0.03m, new DateOnly(2026, 6, 30)),
            ProviderQuarter("DilutedEPS", 0.02m, new DateOnly(2025, 6, 30)),
            Annual("DilutedEPS", 0.30m, 2025),
            Annual("DilutedEPS", 0.20m, 2024),
        };

        var result = FundamentalsScorer.Evaluate(facts);

        result.EpsYoy.Should().Be(0.5m);
        result.EpsYoyBasis.Should().BeNull();
    }

    [Fact]
    public void Evaluate_FiledQuarters_NeverFallBackToAnnualEps()
    {
        var facts = new List<FundamentalFact>
        {
            Fact("DilutedEPS", 0.02m, 2026, "Q2", new DateOnly(2026, 5, 31)),
            Annual("DilutedEPS", 0.30m, 2025),
            Annual("DilutedEPS", 0.20m, 2024),
        };

        var result = FundamentalsScorer.Evaluate(facts);

        result.EpsYoy.Should().BeNull();
        result.EpsYoyBasis.Should().BeNull();
        result.NotEvaluableReasons.Should().Contain("eps_yoy_not_evaluable");
    }

    [Fact]
    public void Evaluate_ProviderQuarters_StayNotEvaluable_WhenTheAnnualEpsCannotResolveEither()
    {
        var facts = new List<FundamentalFact>
        {
            ProviderQuarter("DilutedEPS", 0.02m, new DateOnly(2026, 6, 30)),
            Annual("DilutedEPS", 0.06m, 2025),
            Annual("DilutedEPS", -0.03m, 2024),
        };

        var result = FundamentalsScorer.Evaluate(facts);

        result.EpsYoy.Should().BeNull();
        result.EpsYoyBasis.Should().BeNull();
    }

    [Fact]
    public void Evaluate_FallsBackToAnnualPeriods_WhenFilerHasNoQuarterlyFacts()
    {
        var facts = new List<FundamentalFact>
        {
            Annual("Revenue", 120m, 2025),
            Annual("Revenue", 100m, 2024),
            Annual("GrossProfit", 60m, 2025),
            Annual("GrossProfit", 40m, 2024),
            Annual("DilutedEPS", 3m, 2025),
            Annual("DilutedEPS", 2m, 2024),
        };

        var result = FundamentalsScorer.Evaluate(facts);

        result.Basis.Should().Be(FundamentalsScorer.AnnualBasis);
        result.RevenueYoy.Should().Be(0.2m);
        result.GrossMarginLatest.Should().Be(0.5m);
        result.GrossMarginTrend.Should().BeApproximately(0.5m - 0.4m, 0.0000001m);
        result.EpsYoy.Should().Be(0.5m);
        result.Score.Should().NotBeNull();
        result.NotEvaluableReasons.Should().BeEmpty();
    }

    [Fact]
    public void Evaluate_AnnualBasis_SurfacesMissingComponentsAsNull_NeverFaked()
    {
        var facts = new List<FundamentalFact>
        {
            Annual("Revenue", 120m, 2025),
            Annual("Revenue", 100m, 2024),
        };

        var result = FundamentalsScorer.Evaluate(facts);

        result.Basis.Should().Be(FundamentalsScorer.AnnualBasis);
        result.Score.Should().Be(70);
        result.GrossMarginLatest.Should().BeNull();
        result.GrossMarginTrend.Should().BeNull();
        result.EpsYoy.Should().BeNull();
        result.NotEvaluableReasons.Should().Contain(["gross_margin_not_evaluable", "gross_margin_trend_not_evaluable", "eps_yoy_not_evaluable"]);
    }

    [Fact]
    public void Evaluate_AnnualEpsTurnaroundFromLoss_IsNotEvaluable_NotACollapse()
    {
        var facts = new List<FundamentalFact> { Annual("DilutedEPS", 0.06m, 2025), Annual("DilutedEPS", -0.03m, 2024) };

        var result = FundamentalsScorer.Evaluate(facts);

        result.EpsYoy.Should().BeNull();
        result.Score.Should().BeNull();
    }

    // Quarterly growth off a loss quarter is not evaluable, as on the annual basis: dividing by a loss flips the
    // rate's sign, so a loss-to-profit turn would score as a collapse and a deepening loss as growth. Diluted EPS
    // from the filers' 10-Qs, read from SEC EDGAR on 2026-12-25: Snap's Q3 went from -0.06 to 0.03 (would read
    // -150%, the EPS component clamped to 0); American Airlines' Q3 from -0.17 to -0.41 (+141%, clamped to 100).
    [Theory]
    [InlineData("SNAP", -0.06, 0.03)]
    [InlineData("AAL", -0.17, -0.41)]
    public void Evaluate_QuarterlyEpsOffALossQuarter_IsNotEvaluable(string ticker, decimal priorQ3, decimal latestQ3)
    {
        var facts = new List<FundamentalFact>
        {
            TenQEps(ticker, latestQ3, 2026),
            TenQEps(ticker, priorQ3, 2025),
        };

        var result = FundamentalsScorer.Evaluate(facts);

        result.Basis.Should().Be(FundamentalsScorer.QuarterlyBasis);
        result.EpsYoy.Should().BeNull();
        result.NotEvaluableReasons.Should().Contain("eps_yoy_not_evaluable");
        result.Score.Should().BeNull();
    }

    private static FundamentalFact TenQEps(string ticker, decimal dilutedEps, int fiscalYear)
        => new(
            ticker, "DilutedEPS", "Earnings Per Share, Diluted", "USD/shares", dilutedEps,
            new DateOnly(fiscalYear, 9, 30), "Q3", fiscalYear, "10-Q", PeriodStart: new DateOnly(fiscalYear, 7, 1));

    [Fact]
    public void Evaluate_SingleFiscalYear_IsNotEvaluableForYoyAndTrend()
    {
        var facts = new List<FundamentalFact> { Annual("Revenue", 120m, 2025), Annual("GrossProfit", 60m, 2025) };

        var result = FundamentalsScorer.Evaluate(facts);

        result.RevenueYoy.Should().BeNull();
        result.GrossMarginTrend.Should().BeNull();
        result.GrossMarginLatest.Should().Be(0.5m);
    }

    [Fact]
    public void Evaluate_DomesticFilerWithQuarterlyFacts_StaysOnQuarterlyBasis_EvenAlongsideAnnualFacts()
    {
        var facts = new List<FundamentalFact>
        {
            Fact("Revenue", 120m, 2026, "Q2", new DateOnly(2026, 5, 31)),
            Fact("Revenue", 100m, 2025, "Q2", new DateOnly(2025, 5, 31)),
            // Annual facts present too: they must not influence a quarterly-basis score.
            Fact("Revenue", 900m, 2025, "FY", new DateOnly(2025, 12, 31)),
            Fact("Revenue", 100m, 2024, "FY", new DateOnly(2024, 12, 31)),
        };

        var result = FundamentalsScorer.Evaluate(facts);

        result.Basis.Should().Be(FundamentalsScorer.QuarterlyBasis);
        result.RevenueYoy.Should().Be(0.2m);
        FundamentalsScorer.Score(facts).Score.Should().Be(result.Score);
    }
}
