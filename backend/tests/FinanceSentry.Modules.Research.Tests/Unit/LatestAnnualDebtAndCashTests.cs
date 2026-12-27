namespace FinanceSentry.Modules.Research.Tests.Unit;

using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FluentAssertions;
using Xunit;

/// <summary>
/// The DCF's debt and cash from the latest annual SEC balance sheet when Yahoo has none (the input fill for FISV),
/// on Fiserv's 2025 year-end lines in millions of dollars: long-term debt 27,758, current portion 1,239, cash 798.
/// </summary>
public sealed class LatestAnnualDebtAndCashTests
{
    private static FundamentalFact Annual(string concept, decimal value, string end = "2025-12-31", string unit = "USD")
        => new("FISV", concept, concept, unit, value, DateOnly.Parse(end), "FY", DateOnly.Parse(end).Year, "10-K");

    private static List<FundamentalFact> FiservYearEnd(string end = "2025-12-31") =>
    [
        Annual(DerivedFundamentalsMath.LongTermDebtConcept, 27_758m, end),
        Annual(DerivedFundamentalsMath.CurrentLongTermDebtConcept, 1_239m, end),
        Annual(DerivedFundamentalsMath.CashConcept, 798m, end),
    ];

    [Fact]
    public void Debt_is_the_long_term_line_plus_the_current_portion_and_cash_is_the_year_end_cash()
    {
        var sheet = DerivedFundamentalsMath.LatestAnnualDebtAndCash(FiservYearEnd());

        sheet.Should().NotBeNull();
        sheet!.Debt.Should().Be(28_997m);
        sheet.Cash.Should().Be(798m);
        sheet.Unit.Should().Be("USD");
        sheet.PeriodEnd.Should().Be(new DateOnly(2025, 12, 31));
        sheet.LongTermOnly.Should().BeFalse();
    }

    [Fact]
    public void The_newest_year_is_read_even_when_an_older_one_has_a_fuller_sheet()
    {
        var facts = FiservYearEnd("2024-12-31");
        facts.Add(Annual(DerivedFundamentalsMath.CashConcept, 700m));

        DerivedFundamentalsMath.LatestAnnualDebtAndCash(facts).Should().BeNull(
            "2025 has cash but no debt line, and 2024's debt is not today's debt");
    }

    [Fact]
    public void A_year_with_no_cash_line_gives_nothing_rather_than_zero_cash()
    {
        var facts = FiservYearEnd().Where(f => f.Concept != DerivedFundamentalsMath.CashConcept).ToList();

        DerivedFundamentalsMath.LatestAnnualDebtAndCash(facts).Should().BeNull();
    }

    [Fact]
    public void Debt_with_no_current_borrowings_line_is_the_long_term_line_and_says_so()
    {
        var facts = FiservYearEnd().Where(f => f.Concept != DerivedFundamentalsMath.CurrentLongTermDebtConcept).ToList();

        var sheet = DerivedFundamentalsMath.LatestAnnualDebtAndCash(facts)!;

        sheet.Debt.Should().Be(27_758m);
        sheet.LongTermOnly.Should().BeTrue();
    }

    [Fact]
    public void Lines_in_two_units_give_nothing()
    {
        var facts = FiservYearEnd();
        facts[2] = Annual(DerivedFundamentalsMath.CashConcept, 798m, unit: "EUR");

        DerivedFundamentalsMath.LatestAnnualDebtAndCash(facts).Should().BeNull();
    }
}
