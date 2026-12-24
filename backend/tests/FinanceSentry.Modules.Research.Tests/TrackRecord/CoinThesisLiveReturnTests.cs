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
/// Goal: a coin thesis reads its price under its dollar pair. The live leg of a coin thesis's return is quoted under
/// the symbol its Created event was stamped under: the coin, not the fund that answers to its bare symbol, which
/// would read a 98.9% loss.
/// </summary>
public sealed class CoinThesisLiveReturnTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private readonly FakeThesisRepository theses = new();
    private readonly InMemoryThesisEventRepository events = new();
    private readonly InvestmentThesis thesis;

    public CoinThesisLiveReturnTests()
    {
        thesis = new InvestmentThesis { UserId = UserId, Ticker = "ETH" };
        theses.Theses.Add(thesis);
        events.Rows.Add(new ThesisEvent
        {
            UserId = UserId,
            SubjectType = ThesisSubjectType.Thesis,
            SubjectId = thesis.Id,
            Ticker = "ETH",
            EventType = ThesisEventType.Created,
            Timestamp = new DateTimeOffset(2026, 12, 15, 16, 0, 0, TimeSpan.Zero),
            SubjectPrice = 1379.5851m,
            BenchmarkPrice = 688.57m,
        });
    }

    [Fact]
    public async Task ThesisPerformance_ReadsACoinThesissLatestPrice_UnderItsDollarPair()
    {
        var handler = new GetThesisPerformanceQueryHandler(
            theses, events, CoinPairReadings.MarketData(), new FixedCoinSymbolReader("ETH"),
            new ThesisPerformanceCalculator(), Options.Create(new FrictionConfig()));

        var result = await handler.Handle(new GetThesisPerformanceQuery(UserId, thesis.Id, null), CancellationToken.None);

        result.Should().NotBeNull();
        result!.IsEvaluable.Should().BeTrue();
        result.AbsoluteReturnPct.Should().BeApproximately(13.7530m, 0.0001m);
        result.BenchmarkReturnPct.Should().BeApproximately(7.4996m, 0.0001m);
    }

    [Fact]
    public async Task TrackRecord_ReadsAnActiveCoinThesissLiveLeg_UnderItsDollarPair()
    {
        var handler = new GetTrackRecordQueryHandler(
            theses, events, CoinPairReadings.MarketData(), new FixedCoinSymbolReader("ETH"),
            new ThesisPerformanceCalculator(), Options.Create(new FrictionConfig()));

        var summary = await handler.Handle(new GetTrackRecordQuery(UserId, null, null), CancellationToken.None);

        summary.ExcludedCount.Should().Be(0);
        summary.ByStatus["Active"].Count.Should().Be(1);
        summary.AverageExcessReturnPct.Should().BeApproximately(6.2534m, 0.0001m);
    }
}
