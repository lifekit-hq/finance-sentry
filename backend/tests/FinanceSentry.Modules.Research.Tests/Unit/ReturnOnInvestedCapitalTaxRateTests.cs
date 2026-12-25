namespace FinanceSentry.Modules.Research.Tests.Unit;

using System.Globalization;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FluentAssertions;
using Xunit;

/// <summary>
/// The tax rate return on invested capital applies to operating income. A charge BP's tax did not deduct cut its 2022
/// pre-tax income but not its tax, so the year read a rate above 100%, bounded to 100%, and no NOPAT on 18,039 million
/// of operating income. Figures are each filer's own annual lines as its SEC filing tags them, in millions.
/// </summary>
public sealed class ReturnOnInvestedCapitalTaxRateTests
{
    private const decimal Million = 1_000_000m;

    private static readonly Dictionary<string, List<FundamentalFact>> Filers = new(StringComparer.Ordinal)
    {
        ["BP 2022"] = Year(
            "BP", "2022-12-31", "USD", "20-F", FundamentalFact.IfrsTaxonomy,
            ("OperatingIncome", 18_039), (DerivedFundamentalsMath.IncomeTaxExpenseConcept, 16_762),
            (DerivedFundamentalsMath.PretaxIncomeConcept, 15_405), ("StockholdersEquity", 67_553),
            (DerivedFundamentalsMath.TotalDebtConcept, 46_944), (DerivedFundamentalsMath.CashConcept, 29_195)),
        ["Eni 2024"] = Year(
            "E", "2024-12-31", "EUR", "20-F", FundamentalFact.IfrsTaxonomy,
            ("OperatingIncome", 5_238), (DerivedFundamentalsMath.IncomeTaxExpenseConcept, 3_725),
            (DerivedFundamentalsMath.PretaxIncomeConcept, 6_489), ("StockholdersEquity", 52_785),
            (DerivedFundamentalsMath.TotalDebtConcept, 30_390), (DerivedFundamentalsMath.CashConcept, 8_183)),
        ["Delta 2024"] = Year(
            "DAL", "2024-12-31", "USD", "10-K", FundamentalFact.UsGaapTaxonomy,
            ("OperatingIncome", 5_995), (DerivedFundamentalsMath.IncomeTaxExpenseConcept, 1_201),
            (DerivedFundamentalsMath.PretaxIncomeConcept, 4_658), ("StockholdersEquity", 15_293),
            (DerivedFundamentalsMath.LongTermDebtConcept, 13_546), (DerivedFundamentalsMath.CurrentLongTermDebtConcept, 1_801),
            (DerivedFundamentalsMath.CashConcept, 3_069)),
    };

    public static TheoryData<string, decimal> TaxRates => new()
    {
        // 109% of a pre-tax income below operating income: measured on operating income.
        { "BP 2022", 16_762 * Million / (18_039 * Million) },
        // 57% of a pre-tax income above operating income: a heavy tax regime, kept on pre-tax income.
        { "Eni 2024", 3_725 * Million / (6_489 * Million) },
        // 26% of a pre-tax income below operating income: at or below 40% it stays on pre-tax income, which keeps
        // the tax saved on interest out of NOPAT.
        { "Delta 2024", 1_201 * Million / (4_658 * Million) },
    };

    [Theory]
    [MemberData(nameof(TaxRates))]
    public void Roic_TaxRate_MovesToOperatingIncomeOnlyWhenAboveFortyPercentOfALowerPretaxIncome(string filerYear, decimal expectedRate)
    {
        var roic = DerivedFundamentalsMath.ReturnOnInvestedCapital(Filers[filerYear], 5).Should().ContainSingle().Subject;

        roic.EffectiveTaxRate.Should().Be(expectedRate);
    }

    [Fact]
    public void Roic_BpsWriteOffYear_KeepsOperatingIncomeLessTheYearsTax_NotZero()
    {
        var roic = DerivedFundamentalsMath.ReturnOnInvestedCapital(Filers["BP 2022"], 5).Single();

        // 18,039 - 16,762 = 1,277 million, over invested capital of 46,944 + 67,553 - 29,195 = 85,302 million.
        roic.Nopat.Should().BeApproximately(1_277 * Million, 1m);
        roic.ReturnOnInvestedCapital.Should().BeApproximately(1_277m / 85_302m, 0.000_000_001m);
        roic.Reason.Should().Contain("measured on operating income").And.Contain("108.8%");
    }

    private static List<FundamentalFact> Year(
        string ticker, string end, string unit, string form, string taxonomy, params (string Concept, decimal Millions)[] lines)
    {
        var periodEnd = DateOnly.Parse(end, CultureInfo.InvariantCulture);
        return lines
            .Select(l => new FundamentalFact(
                ticker, l.Concept, l.Concept, unit, l.Millions * Million, periodEnd, "FY", periodEnd.Year, form, taxonomy))
            .ToList();
    }
}
