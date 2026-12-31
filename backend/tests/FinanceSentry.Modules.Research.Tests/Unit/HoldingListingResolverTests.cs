namespace FinanceSentry.Modules.Research.Tests.Unit;

using FinanceSentry.Modules.Research.Application.Services.Etf;
using FinanceSentry.Modules.Research.Infrastructure.Sources;
using FluentAssertions;
using Xunit;

/// <summary>
/// A fund holding listed under a symbol that is not an equity is re-resolved before it is scored. Yahoo search responses
/// recorded on 2026-12-31 for the Roundhill Memory ETF's three listed holdings: Yahoo's topHoldings names Samsung
/// Electronics as 005930.KQ and SK hynix as 000660.KQ (KOSDAQ fund stubs that search does not return), and First American
/// Government Obligations Fund as FGXXX (a money-market fund).
/// </summary>
public sealed class HoldingListingResolverTests
{
    private static readonly string FixtureDir = Path.Combine(AppContext.BaseDirectory, "Unit", "Fixtures", "Yahoo");

    [Fact]
    public void AMoneyMarketFund_IsCash()
    {
        var search = Search("FGXXX");

        YahooHoldingListingResolver.Decide("FGXXX", "First American Government Obligs X", search, search)
            .Should().Be(HoldingListing.Cash);
    }

    [Theory]
    [InlineData("005930.KQ", "Samsung Electronics Co Ltd", "005930", "005930.KS")]
    [InlineData("000660.KQ", "SK hynix Inc", "000660", "000660.KS")]
    public void AFundStubOfAListedCompany_ResolvesToTheSameCodesEquityListing(
        string listed, string name, string code, string equity)
    {
        YahooHoldingListingResolver.Decide(listed, name, Search(listed), Search(code))
            .Should().Be(HoldingListing.Equity(equity));
    }

    [Fact]
    public void AnEquityUnderTheSameCode_IsNotTaken_WhenItsNameIsAnotherCompanys()
    {
        YahooHoldingListingResolver.Decide("000660.KQ", "Samsung Electronics Co Ltd", Search("000660.KQ"), Search("000660"))
            .Should().Be(HoldingListing.Unresolved);
    }

    private static string Search(string query) =>
        File.ReadAllText(Path.Combine(FixtureDir, $"search-{query}-2026-12-31.json"));
}
