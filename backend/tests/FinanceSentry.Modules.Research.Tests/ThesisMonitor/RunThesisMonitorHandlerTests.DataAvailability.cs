namespace FinanceSentry.Modules.Research.Tests.ThesisMonitor;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research.Application.Commands;
using FinanceSentry.Modules.Research.Application.Queries;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;
using FluentAssertions;
using Xunit;

/// <summary>
/// The monitor run of 2026-12-24 reported a coin thesis's price_drawdown trigger blind (no_price_history), while
/// get_thesis_evaluability reported the same thesis fully covered: the report checked only that each trigger was
/// well formed. Here the monitor reads a coin's price where the price source quotes it, and the report says what
/// the monitor's run found.
/// </summary>
public partial class RunThesisMonitorHandlerTests
{
    // SOL-USD daily closes from the Yahoo chart endpoint, 2026-12-13 to 2026-12-24, rounded to four places.
    // The same endpoint quotes the bare symbol SOL as a delisted equity with no closes.
    private static readonly IReadOnlyList<DailyClose> SolUsdCloses =
    [
        new(new DateOnly(2026, 12, 13), 57.4743m),
        new(new DateOnly(2026, 12, 14), 55.7936m),
        new(new DateOnly(2026, 12, 15), 54.8685m),
        new(new DateOnly(2026, 12, 16), 54.1541m),
        new(new DateOnly(2026, 12, 17), 55.9877m),
        new(new DateOnly(2026, 12, 18), 57.6936m),
        new(new DateOnly(2026, 12, 19), 60.2820m),
        new(new DateOnly(2026, 12, 20), 59.4429m),
        new(new DateOnly(2026, 12, 21), 58.0067m),
        new(new DateOnly(2026, 12, 22), 60.4073m),
        new(new DateOnly(2026, 12, 23), 59.1451m),
        new(new DateOnly(2026, 12, 24), 60.3200m),
    ];

    [Fact]
    public async Task ACoinTheOwnerHolds_IsPricedUnderItsDollarPair_NotTheListedSymbolOfTheSameName()
    {
        var thesis = new InvestmentThesis
        {
            Id = Guid.NewGuid(),
            UserId = UserId,
            Ticker = "SOL",
            ThesisText = "Coin thesis",
            InvalidationTriggers =
            [
                new ThesisInvalidationTrigger(ThesisMetric.PriceDrawdown, ThesisTriggerDirection.GreaterThan, 0.5m),
            ],
            CreatedAt = new DateTimeOffset(2026, 12, 13, 0, 0, 0, TimeSpan.Zero),
        };
        var repo = new FakeThesisRepository([thesis]);
        var marketData = new FakeMarketDataService(new Dictionary<string, IReadOnlyList<DailyClose>>
        {
            ["SOL-USD"] = SolUsdCloses,
        });
        var holdings = new List<CryptoHoldingSummary>
        {
            new("SOL", 10m, 0m, 603.20m, new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc), "binance"),
            new("USD", 50m, 0m, 50m, new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc), "binance", IsVenueFiat: true),
        };
        var handler = BuildHandler(
            repo, new StubFundamentalsService([]), new FakeAlertGeneratorService(), marketData, cryptoHoldings: holdings);

        var summary = await handler.Handle(new RunThesisMonitorCommand(UserId), CancellationToken.None);

        summary.Unmonitorable.Should().BeEmpty();
        repo.Snapshots.Should().ContainSingle().Which.EvaluableKeys.Should().ContainSingle()
            .Which.Should().StartWith(ThesisMetric.PriceDrawdown + "|SOL|");
    }

    [Fact]
    public async Task Evaluability_ReportsWhatTheMonitorsLastRunFound_NotOnlyThatEachTriggerIsWellFormed()
    {
        // The quarter's gross margin evaluates; revenue_yoy has no quarter a year earlier, so the run is blind on it.
        var yoy = new ThesisInvalidationTrigger(ThesisMetric.RevenueYoy, ThesisTriggerDirection.LessThan, 0m);
        var thesis = Thesis([GrossMarginTrigger, yoy]);
        var repo = new FakeThesisRepository([thesis]);
        var monitor = BuildHandler(repo, new StubFundamentalsService(HealthyGrossMarginFacts()), new FakeAlertGeneratorService());

        var summary = await monitor.Handle(new RunThesisMonitorCommand(UserId), CancellationToken.None);
        var report = (await new GetThesisEvaluabilityQueryHandler(repo)
            .Handle(new GetThesisEvaluabilityQuery(UserId), CancellationToken.None)).Single();

        var blind = summary.Unmonitorable.Single().Triggers.Single();
        blind.Metric.Should().Be(ThesisMetric.RevenueYoy);
        report.FullyCovered.Should().BeFalse();
        report.EvaluableCount.Should().Be(1);
        report.Triggers.Single(t => t.Metric == ThesisMetric.GrossMargin).IsEvaluable.Should().BeTrue();
        report.Triggers.Single(t => t.Metric == ThesisMetric.RevenueYoy)
            .Should().Match<ThesisTriggerEvaluabilityView>(t => !t.IsEvaluable && t.Reason == blind.Reason);
        report.MonitoredAt.Should().Be(repo.Snapshots.Single().At);
    }
}
