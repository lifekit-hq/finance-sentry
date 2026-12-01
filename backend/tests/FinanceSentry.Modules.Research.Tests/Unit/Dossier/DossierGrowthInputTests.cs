namespace FinanceSentry.Modules.Research.Tests.Unit.Dossier;

using FinanceSentry.Modules.Research.Application.Queries;
using FinanceSentry.Modules.Research.Domain;
using FluentAssertions;
using Xunit;

public class DossierGrowthInputTests
{
    private const string Eps = "DilutedEPS";

    [Fact]
    public void PositiveBaseYoy_PositivePrior_IsTheChange()
    {
        var facts = new[] { Fact(Eps, 2026, "Q2", 1.2m), Fact(Eps, 2025, "Q2", 1.0m) };

        GetAssetDossierQueryHandler.PositiveBaseYoy(facts, Eps, ThesisPeriodType.Quarter).Should().Be(0.2m);
    }

    [Theory]
    [InlineData("Q2", ThesisPeriodType.Quarter)]
    [InlineData("FY", ThesisPeriodType.Annual)]
    public void PositiveBaseYoy_LossToProfitTurnaround_IsNotEvaluable(string period, ThesisPeriodType periodType)
    {
        var facts = new[] { Fact(Eps, 2026, period, 0.20m), Fact(Eps, 2025, period, -0.40m) };

        GetAssetDossierQueryHandler.PositiveBaseYoy(facts, Eps, periodType).Should().BeNull();
    }

    [Fact]
    public void PositiveBaseYoy_NarrowingLoss_IsNotEvaluable()
    {
        var facts = new[] { Fact(Eps, 2026, "Q2", -0.10m), Fact(Eps, 2025, "Q2", -0.40m) };

        GetAssetDossierQueryHandler.PositiveBaseYoy(facts, Eps, ThesisPeriodType.Quarter).Should().BeNull();
    }

    [Fact]
    public void PositiveBaseYoy_ZeroPrior_IsNotEvaluable()
    {
        var facts = new[] { Fact("Revenue", 2026, "Q2", 10m), Fact("Revenue", 2025, "Q2", 0m) };

        GetAssetDossierQueryHandler.PositiveBaseYoy(facts, "Revenue", ThesisPeriodType.Quarter).Should().BeNull();
    }

    [Fact]
    public void PositiveBaseYoy_NoPriorYearFact_IsNotEvaluable()
    {
        var facts = new[] { Fact(Eps, 2026, "Q2", 1.2m) };

        GetAssetDossierQueryHandler.PositiveBaseYoy(facts, Eps, ThesisPeriodType.Quarter).Should().BeNull();
    }

    [Fact]
    public void PositiveBaseYoy_NoFactsForTheConcept_IsNotEvaluable()
    {
        var facts = new[] { Fact("Revenue", 2026, "Q2", 10m) };

        GetAssetDossierQueryHandler.PositiveBaseYoy(facts, Eps, ThesisPeriodType.Quarter).Should().BeNull();
    }

    [Fact]
    public void PositiveBaseYoy_RevenueAfterA10KLands_StaysOnTheLatestReportedQuarter()
    {
        // FY2025 and FY2024 are filed, so the monitor's series derives Q4 2025 (400 - 270 = 130) and Q4 2024
        // (300 - 210 = 90, +44%). The dossier reads the latest 10-Q, Q3 2025 against Q3 2024: 100 vs 80, +25%.
        var facts = new[]
        {
            Revenue("2025-12-31", 400m, "FY", 2025, "10-K"),
            Revenue("2025-09-30", 100m, "Q3", 2025, "10-Q"),
            Revenue("2025-06-30", 90m, "Q2", 2025, "10-Q"),
            Revenue("2025-03-31", 80m, "Q1", 2025, "10-Q"),
            Revenue("2024-12-31", 300m, "FY", 2024, "10-K"),
            Revenue("2024-09-30", 80m, "Q3", 2024, "10-Q"),
            Revenue("2024-06-30", 70m, "Q2", 2024, "10-Q"),
            Revenue("2024-03-31", 60m, "Q1", 2024, "10-Q"),
        };

        GetAssetDossierQueryHandler.PositiveBaseYoy(facts, "Revenue", ThesisPeriodType.Quarter).Should().Be(0.25m);
    }

    private static FundamentalFact Revenue(string end, decimal value, string period, int fiscalYear, string form)
        => new("T", "Revenue", "Revenues", "USD", value, DateOnly.Parse(end), period, fiscalYear, form);

    private static FundamentalFact Fact(string concept, int year, string period, decimal value)
        => new("T", concept, concept, "USD", value, new DateOnly(year, 6, 30), period, year, "10-Q");
}
