namespace FinanceSentry.Modules.Research.Tests.ThesisMonitor;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research.Application.Commands;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;
using FluentAssertions;
using Xunit;

/// <summary>
/// The monitor run of 2026-12-24 reported a coin thesis's price_drawdown trigger blind (no_price_history): it asked
/// the price source for the bare coin symbol, which the source quotes as an unrelated listed security. Here the
/// monitor reads a held coin's price under its dollar pair.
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
}
