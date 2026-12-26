namespace FinanceSentry.Modules.Research.Tests.TrackRecord;

using FinanceSentry.Modules.Research.Application.Queries;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Tests.Persistence;
using FinanceSentry.Modules.Research.Tests.Retrieval;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Xunit;

/// <summary>
/// Goal: the CRYPTO umbrella thesis's performance and track record are priced on the measure the owner chose for it
/// (BITW) instead of staying unevaluable because the price source has no CRYPTO symbol. Its Created event carries
/// BITW's close, as the weekly backfill stamps it, and the live leg reads BITW's latest price.
/// </summary>
public sealed class UmbrellaThesisLiveReturnTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private static readonly FixedCoinSymbolReader PricedOnBitw = FixedCoinSymbolReader.None.WithPriceProxy("CRYPTO", "BITW");

    private readonly FakeThesisRepository theses = new();
    private readonly InMemoryThesisEventRepository events = new();
    private readonly InvestmentThesis thesis;

    public UmbrellaThesisLiveReturnTests()
    {
        thesis = new InvestmentThesis { UserId = UserId, Ticker = "CRYPTO", PriceProxyTicker = "BITW" };
        theses.Theses.Add(thesis);
        events.Rows.Add(new ThesisEvent
        {
            UserId = UserId,
            SubjectType = ThesisSubjectType.Thesis,
            SubjectId = thesis.Id,
            Ticker = "CRYPTO",
            EventType = ThesisEventType.Created,
            Timestamp = new DateTimeOffset(2026, 12, 15, 16, 0, 0, TimeSpan.Zero),
            SubjectPrice = 29.44m,
            BenchmarkPrice = 688.57m,
        });
    }

    [Fact]
    public async Task ThesisPerformance_ReadsAnUmbrellaThesissLatestPrice_FromItsStandIn()
    {
        var handler = new GetThesisPerformanceQueryHandler(
            theses, events, CoinPairReadings.MarketData(), PricedOnBitw,
            new ThesisPerformanceCalculator(), Options.Create(new FrictionConfig()));

        var result = await handler.Handle(new GetThesisPerformanceQuery(UserId, thesis.Id, null), CancellationToken.None);

        result.Should().NotBeNull();
        result!.IsEvaluable.Should().BeTrue();
        result.AbsoluteReturnPct.Should().BeApproximately(9.6807m, 0.0001m);
        result.BenchmarkReturnPct.Should().BeApproximately(7.4996m, 0.0001m);
    }

    [Fact]
    public async Task TrackRecord_ReadsAnActiveUmbrellaThesissLiveLeg_FromItsStandIn()
    {
        var handler = new GetTrackRecordQueryHandler(
            theses, events, CoinPairReadings.MarketData(), PricedOnBitw,
            new ThesisPerformanceCalculator(), Options.Create(new FrictionConfig()));

        var summary = await handler.Handle(new GetTrackRecordQuery(UserId, null, null), CancellationToken.None);

        summary.ExcludedCount.Should().Be(0);
        summary.ByStatus["Active"].Count.Should().Be(1);
        summary.AverageExcessReturnPct.Should().BeApproximately(2.1811m, 0.0001m);
    }
}
