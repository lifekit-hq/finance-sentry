namespace FinanceSentry.Tests.Unit.BankSync.Application;

using System.Text.Json;
using FinanceSentry.Core.Headlines;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.BankSync.Application.Services;
using FinanceSentry.Modules.BankSync.Domain.Repositories;
using FluentAssertions;
using Moq;
using Xunit;

/// <summary>
/// The dashboard's net worth and its record (issue 1577: Home carries only what it reads): the total is the
/// live sum, and the book adds only its quality signals and the sources registered after the original three.
/// </summary>
public class DashboardNetWorthTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private static DashboardQueryService Build(IBookFiguresService? bookFigures, decimal bankTotalUsd = 1_000m)
    {
        var aggregation = new Mock<IAggregationService>();
        aggregation.Setup(s => s.GetAccountCountByTypeAsync(UserId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        aggregation.Setup(s => s.GetTotalNetWorthUsdAsync(UserId, It.IsAny<CancellationToken>())).ReturnsAsync(bankTotalUsd);

        var counterparties = new Mock<ICounterpartyClassificationService>();
        counterparties.Setup(s => s.ClassifyForWindowAsync(UserId, It.IsAny<int>(), It.IsAny<CancellationToken>()))
                      .ReturnsAsync(new CounterpartyClassificationResult([], []));
        var moneyFlow = new Mock<IMoneyFlowStatisticsService>();
        moneyFlow.Setup(s => s.GetMonthlyFlowAsync(UserId, It.IsAny<CounterpartyClassificationResult>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                 .ReturnsAsync([]);
        return new DashboardQueryService(
            aggregation.Object,
            moneyFlow.Object,
            counterparties.Object,
            new Mock<ISyncJobRepository>().Object,
            bookFigures: bookFigures);
    }

    private static IBookFiguresService BookOf(BookFigures figures)
    {
        var book = new Mock<IBookFiguresService>();
        book.Setup(b => b.ReadAsync(UserId, It.IsAny<CancellationToken>())).ReturnsAsync(figures);
        return book.Object;
    }

    [Fact]
    public async Task NetWorthHeadline_DescribesTheLiveTotal_AsACompleteValue()
    {
        var figures = new BookFigures(
            CashUsd: 700m, BankingCashUsd: 500m, BrokerageCashUsd: 150m, InvestedValueUsd: 9_300m,
            TotalValueUsd: 10_000m, Positions: [], IsStale: false, StaleSources: [], VenueCashUsd: 50m);

        var data = await Build(BookOf(figures), bankTotalUsd: 1_000m).GetDashboardDataAsync(UserId);

        data.TotalNetWorthUsd.Should().Be(1_000m, "the headline stays the live bank + crypto + brokerage sum");
        data.NetWorthHeadline!.Amount.Should().Be(1_000m, "the record describes the live total, not the book total");
        data.NetWorthHeadline.Scope.Should().Be(HeadlineScope.Umbrella);
        data.NetWorthHeadline.Quality.Should().Be(HeadlineQuality.Complete);
    }

    [Fact]
    public async Task NetWorthHeadline_StaleBook_DegradesTheTotal()
    {
        var figures = new BookFigures(
            CashUsd: 700m, BankingCashUsd: 700m, BrokerageCashUsd: 0m, InvestedValueUsd: 0m,
            TotalValueUsd: 700m, Positions: [], IsStale: true, StaleSources: ["crypto"]);

        var data = await Build(BookOf(figures)).GetDashboardDataAsync(UserId);

        data.NetWorthHeadline!.Quality.Should().Be(HeadlineQuality.Degraded);
        data.NetWorthHeadline.Reasons.Should().Contain(new HeadlineReason(HeadlineReasonCode.StaleSource, "crypto"));
    }

    // The frontend's DashboardData model is this shape: a figure nothing reads is not computed or sent.
    [Fact]
    public async Task Payload_CarriesOnlyWhatHomeReads()
    {
        var data = await Build(null).GetDashboardDataAsync(UserId);

        JsonSerializer.SerializeToElement(data, JsonSerializerOptions.Web).EnumerateObject().Select(p => p.Name)
            .Should().BeEquivalentTo(
                "totalNetWorthUsd", "accountCount", "monthlyFlow", "lastSyncTimestamp", "windowFlow",
                "baseCurrency", "netWorthHeadline");
        JsonSerializer.SerializeToElement(new DashboardFlow("2026-10", 1m, 2m), JsonSerializerOptions.Web)
            .EnumerateObject().Select(p => p.Name)
            .Should().BeEquivalentTo("month", "inflowUsd", "outflowUsd");
    }

    [Fact]
    public async Task Total_CountsASourceRegisteredAfterTheOriginalThree_AndStaysAtBankSumWithout()
    {
        var fund = new BookSourceReading(
            "fund", EconomyKind.Fund,
            new WealthSourceReading(0m, [new BookFigurePosition("FUND", "fund", 1m, null, 700m, "fund")]));
        var withFund = new BookFigures(
            CashUsd: 700m, BankingCashUsd: 700m, BrokerageCashUsd: 0m, InvestedValueUsd: 700m,
            TotalValueUsd: 1_400m, Positions: [], IsStale: false, StaleSources: [])
        {
            Sources =
            [
                new("banking", EconomyKind.Bank, new WealthSourceReading(700m, [])),
                fund,
            ],
        };
        var withoutFund = withFund with { Sources = [withFund.Sources[0]] };

        var counted = await Build(BookOf(withFund), bankTotalUsd: 1_000m).GetDashboardDataAsync(UserId);
        var original = await Build(BookOf(withoutFund), bankTotalUsd: 1_000m).GetDashboardDataAsync(UserId);

        original.TotalNetWorthUsd.Should().Be(1_000m, "the three original sources total exactly as before");
        counted.TotalNetWorthUsd.Should().Be(1_700m);
        counted.NetWorthHeadline!.Amount.Should().Be(1_700m);
    }
}
