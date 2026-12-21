namespace FinanceSentry.Tests.Unit.MoneySemantics;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Radar.Application.Services;
using FinanceSentry.Modules.Radar.Domain;
using FinanceSentry.Modules.Radar.Domain.Ports;
using FinanceSentry.Modules.Radar.Domain.Repositories;
using FluentAssertions;
using Moq;
using Xunit;

/// <summary>
/// Issue #1626, audit rows 13 to 15 (docs/audits/calculation-audit-2026-12.md): the Home "Book vs S&amp;P 500" card's
/// 1Y and 3M rows and the QQQ context figure, from one fixed brokerage history with no deposits or withdrawals.
/// The expected values are worked out by hand from docs/money-semantics.md section 10 (time-weighted return,
/// chained between snapshots; SPY and QQQ over the book's own dates).
/// <list type="bullet">
/// <item>Book: 10,000 a year ago, 11,000 three months ago, 12,100 today. 1Y = 12,100 / 10,000 - 1 = +21.00%; 3M = 12,100 / 11,000 - 1 = +10.00%.</item>
/// <item>SPY: 400, 440, 460. 1Y = +15.00%; 3M = 460 / 440 - 1 = +4.5455%. Deltas: +6.00 and +5.45 points.</item>
/// <item>QQQ: 300, 330, 372. 1Y = +24.00%; 3M = 372 / 330 - 1 = +12.7273%. Book minus QQQ on 1Y: -3.00 points.</item>
/// </list>
/// The since-inception row is not asserted here: the service serves no such period (issue 1575, audit row A).
/// </summary>
public sealed class HomeBookVsSpyKnownAnswerTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private static DailyBar Bar(string ticker, DateOnly date, decimal adjClose) => new()
    {
        Id = Guid.NewGuid(),
        Ticker = ticker,
        Date = date,
        Open = adjClose,
        High = adjClose,
        Low = adjClose,
        Close = adjClose,
        AdjClose = adjClose,
        Volume = 1_000_000,
    };

    private static DailyPortfolioValue Total(DateOnly date, decimal total) => new(date, total, null, total);

    private static async Task<IReadOnlyList<PeriodTwr>> PeriodsAsync()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var threeMonthsAgo = today.AddMonths(-3);
        var yearAgo = today.AddYears(-1);
        var bars = new Mock<IDailyBarRepository>();
        bars.Setup(r => r.GetSinceAsync("SPY", It.IsAny<DateOnly>(), default))
            .ReturnsAsync([Bar("SPY", yearAgo, 400m), Bar("SPY", threeMonthsAgo, 440m), Bar("SPY", today, 460m)]);
        bars.Setup(r => r.GetSinceAsync("QQQ", It.IsAny<DateOnly>(), default))
            .ReturnsAsync([Bar("QQQ", yearAgo, 300m), Bar("QQQ", threeMonthsAgo, 330m), Bar("QQQ", today, 372m)]);
        var portfolio = new Mock<IPortfolioValueSource>();
        portfolio.Setup(p => p.GetAsync(UserId, It.IsAny<DateOnly>(), today, default)).ReturnsAsync(
            [Total(yearAgo, 10_000m), Total(threeMonthsAgo, 11_000m), Total(today, 12_100m)]);
        var holdings = new Mock<IHoldingsHistorySource>();
        holdings.Setup(h => h.GetBrokerageCapturesAsync(It.IsAny<Guid>(), It.IsAny<DateOnly>(), default)).ReturnsAsync([]);
        var flows = new Mock<IBrokerageFlowReader>();
        flows.Setup(f => f.ReadAsync(UserId, It.IsAny<DateOnly>(), default)).ReturnsAsync(new SleeveFlowReading(
            [new FlowSourceCoverage("ibkr", yearAgo.AddDays(-30), true)], []));

        var result = await new BookPerformanceService(bars.Object, portfolio.Object, holdings.Object, flows.Object)
            .GetAsync(UserId, [BookPerformancePeriod.ThreeMonths, BookPerformancePeriod.OneYear]);
        return result.Periods;
    }

    [Fact]
    public async Task OneYear_BookIs21Percent_SpyIs15_DeltaIs6Points_QqqIs24_BookMinusQqqIsMinus3Points()
    {
        var period = (await PeriodsAsync()).Single(p => p.Period == BookPerformancePeriod.OneYear);

        period.BookTwr.Should().BeApproximately(0.2100m, 0.00005m);
        period.SpyTwr.Should().BeApproximately(0.1500m, 0.00005m);
        period.Delta.Should().BeApproximately(0.0600m, 0.00005m);
        period.QqqTwr.Should().BeApproximately(0.2400m, 0.00005m);
        period.QqqDelta.Should().BeApproximately(-0.0300m, 0.00005m);
    }

    [Fact]
    public async Task ThreeMonths_BookIs10Percent_SpyIs4_55_DeltaIs5_45Points_QqqIs12_73()
    {
        var period = (await PeriodsAsync()).Single(p => p.Period == BookPerformancePeriod.ThreeMonths);

        period.BookTwr.Should().BeApproximately(0.1000m, 0.00005m);
        period.SpyTwr.Should().BeApproximately(0.0455m, 0.00005m);
        period.Delta.Should().BeApproximately(0.0545m, 0.00005m);
        period.QqqTwr.Should().BeApproximately(0.1273m, 0.00005m);
    }
}
