namespace FinanceSentry.Modules.Research.Tests.Scorecards;

using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Application.Services.Fundamentals;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Fundamentals;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FinanceSentry.Modules.Research.Infrastructure.Caching;
using FinanceSentry.Modules.Research.Tests.Unit;
using FluentAssertions;
using Moq;
using Xunit;

/// <summary>
/// What the Business checks are fed (FIS-77 plan: three fiscal years from the filings the app already reads): the years are
/// the newest three, EBITDA and interest cover come only from a statement in the same currency and fiscal year as the chain's
/// operating income (a ratio never mixes providers, review finding ebitda-mixes-providers), and a day's read is cached.
/// </summary>
public sealed class BusinessInputsReaderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

    private static FundamentalFact Annual(string concept, int year, decimal value, string unit = "USD") =>
        new("ACME", concept, concept, unit, value, new DateOnly(year, 12, 31), "FY", year, "10-K");

    private static DcfAnnualPeriod Statement(int year, decimal? depreciation, decimal? interest, int dayOffset = 0) =>
        new(
            PeriodEnd: new DateOnly(year, 12, 31).AddDays(dayOffset),
            Revenue: null,
            OperatingIncome: null,
            TaxProvision: null,
            PretaxIncome: null,
            UnusualItems: null,
            InterestExpense: interest,
            DepreciationAndAmortization: depreciation,
            CapitalExpenditure: null,
            ChangeInWorkingCapital: null);

    private static (BusinessInputsReader Reader, Mock<IFundamentalsService> Fundamentals, Mock<IDcfInputsSource> Statements) Build(
        IReadOnlyList<FundamentalFact> facts, DcfInputs? statements)
    {
        var fundamentals = new Mock<IFundamentalsService>();
        fundamentals.Setup(f => f.GetFundamentalsAsync("ACME", It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FundamentalsResult("ACME", facts, new FundamentalsCoverage(FundamentalsCoverageStatus.Covered, null, null, [])));
        var source = new Mock<IDcfInputsSource>();
        source.Setup(s => s.GetAsync("ACME", It.IsAny<CancellationToken>())).ReturnsAsync(statements);
        var clock = new ManualTimeProvider(Now);
        var reader = new BusinessInputsReader(
            fundamentals.Object, source.Object, new TtlCache<IReadOnlyList<BusinessYear>>(clock, TimeSpan.FromHours(24), 10), clock);
        return (reader, fundamentals, source);
    }

    private static readonly FundamentalFact[] FourYearsOfOperatingIncome =
    [
        Annual("OperatingIncome", 2022, 100m),
        Annual("OperatingIncome", 2023, 120m),
        Annual("OperatingIncome", 2024, 150m),
        Annual("OperatingIncome", 2025, 200m),
    ];

    [Fact]
    public async Task ReadsTheNewestThreeFiscalYears_NewestFirst()
    {
        var (reader, _, _) = Build(FourYearsOfOperatingIncome, null);

        var years = await reader.ReadAsync("ACME", CancellationToken.None);

        years.Select(y => y.PeriodEnd.Year).Should().Equal(2025, 2024, 2023);
        years.Select(y => y.OperatingIncome).Should().Equal(200m, 150m, 120m);
    }

    [Fact]
    public async Task Ebitda_AndInterest_AreReadFromTheStatementOfTheSameCurrencyAndYear()
    {
        var statements = new DcfInputs([Statement(2025, depreciation: 40m, interest: 12m), Statement(2024, 35m, 10m)], null, null, "USD");
        var (reader, _, _) = Build(FourYearsOfOperatingIncome, statements);

        var years = await reader.ReadAsync("ACME", CancellationToken.None);

        years[0].Ebitda.Should().Be(240m, "operating income 200 plus depreciation 40");
        years[0].InterestExpense.Should().Be(12m);
        years[1].Ebitda.Should().Be(185m);
    }

    [Fact]
    public async Task Ebitda_AndInterest_AreUnread_WhenTheStatementIsInAnotherCurrency()
    {
        var statements = new DcfInputs([Statement(2025, 40m, 12m)], null, null, "EUR");
        var (reader, _, _) = Build(FourYearsOfOperatingIncome, statements);

        var years = await reader.ReadAsync("ACME", CancellationToken.None);

        years[0].OperatingIncome.Should().Be(200m, "the chain's own figure is still read");
        years[0].Ebitda.Should().BeNull();
        years[0].InterestExpense.Should().BeNull();
    }

    [Fact]
    public async Task Ebitda_AndInterest_AreUnread_WhenTheStatementNamesNoSingleCurrency()
    {
        var statements = new DcfInputs([Statement(2025, 40m, 12m)], null, null, null);
        var (reader, _, _) = Build(FourYearsOfOperatingIncome, statements);

        var years = await reader.ReadAsync("ACME", CancellationToken.None);

        years[0].Ebitda.Should().BeNull();
    }

    [Theory]
    [InlineData(45, true)]
    [InlineData(46, false)]
    public async Task AStatementMatchesAFiscalYear_WithinFortyFiveDaysOfItsEnd(int dayOffset, bool matched)
    {
        var statements = new DcfInputs([Statement(2025, 40m, 12m, dayOffset)], null, null, "USD");
        var (reader, _, _) = Build(FourYearsOfOperatingIncome, statements);

        var years = await reader.ReadAsync("ACME", CancellationToken.None);

        years[0].Ebitda.HasValue.Should().Be(matched);
    }

    [Fact]
    public async Task ADaysRead_IsCached_PerShare()
    {
        var (reader, fundamentals, _) = Build(FourYearsOfOperatingIncome, null);

        await reader.ReadAsync("ACME", CancellationToken.None);
        await reader.ReadAsync(" acme ", CancellationToken.None);

        fundamentals.Verify(f => f.GetFundamentalsAsync("ACME", It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}
