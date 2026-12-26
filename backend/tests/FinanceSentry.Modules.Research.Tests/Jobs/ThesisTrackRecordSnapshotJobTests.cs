namespace FinanceSentry.Modules.Research.Tests.Jobs;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Repositories;
using FinanceSentry.Modules.Research.Infrastructure.Jobs;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

public class ThesisTrackRecordSnapshotJobTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    // Bug fixed: the backfill stamped a pending event with the day the job ran, so a July event carried December prices.
    [Fact]
    public async Task ExecuteAsync_BackfillsAPendingEvent_AtItsOwnDaysCloses_NotTheQuoteOnTheDayTheJobRuns()
    {
        var pending = Pending("MU", new DateTimeOffset(2026, 12, 15, 14, 30, 0, TimeSpan.Zero));
        var events = EventsWithPending(pending);

        await Job(events, NoTheses(), FixedCoinSymbolReader.None).ExecuteAsync();

        pending.PricesPending.Should().BeFalse();
        pending.SubjectPrice.Should().Be(743.26m);
        pending.BenchmarkPrice.Should().Be(688.57m);
        events.Verify(r => r.UpdatePricesAsync(pending, It.IsAny<CancellationToken>()), Times.Once);
    }

    // Goal: a coin thesis reads its price under its dollar pair. A coin trades on a Saturday; the benchmark does not.
    [Fact]
    public async Task ExecuteAsync_BackfillsAWeekendCoinEvent_AtThePairsDayClose_AndTheBenchmarksNextTradingDay()
    {
        var pending = Pending("SOL", new DateTimeOffset(2026, 12, 19, 9, 0, 0, TimeSpan.Zero));
        var events = EventsWithPending(pending);

        await Job(events, NoTheses(), new FixedCoinSymbolReader("SOL")).ExecuteAsync();

        pending.PricesPending.Should().BeFalse();
        pending.Ticker.Should().Be("SOL");
        pending.SubjectPrice.Should().Be(60.282m);
        pending.BenchmarkPrice.Should().Be(731.48m);
    }

    // Goal: the CRYPTO umbrella thesis's events are priced on the measure the owner chose for it (BITW) instead of
    // staying pending because the price source has no CRYPTO symbol.
    [Fact]
    public async Task ExecuteAsync_BackfillsAnUmbrellaThesissEvent_AtItsStandInsDayClose()
    {
        var pending = Pending("CRYPTO", new DateTimeOffset(2026, 12, 15, 14, 30, 0, TimeSpan.Zero));
        var events = EventsWithPending(pending);

        await Job(events, NoTheses(), FixedCoinSymbolReader.None.WithPriceProxy("CRYPTO", "BITW")).ExecuteAsync();

        pending.PricesPending.Should().BeFalse();
        pending.Ticker.Should().Be("CRYPTO");
        pending.SubjectPrice.Should().Be(29.44m);
        pending.BenchmarkPrice.Should().Be(688.57m);
    }

    // Same bug: no close dated before the event's day stands in for it, though an earlier event in the same batch
    // brings those closes in.
    [Fact]
    public async Task ExecuteAsync_LeavesAnEventPending_WhileItsDayHasNoCloseYet()
    {
        var earlier = Pending("MU", new DateTimeOffset(2026, 12, 15, 14, 30, 0, TimeSpan.Zero));
        var pending = Pending("MU", new DateTimeOffset(2026, 12, 25, 15, 0, 0, TimeSpan.Zero));
        var events = EventsWithPending(earlier, pending);

        await Job(events, NoTheses(), FixedCoinSymbolReader.None).ExecuteAsync();

        pending.PricesPending.Should().BeTrue();
        pending.SubjectPrice.Should().BeNull();
        events.Verify(r => r.UpdatePricesAsync(pending, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_AppendsSnapshotEvent_ForActiveThesisWithNoTerminalEvent()
    {
        var thesis = new InvestmentThesis { UserId = UserId, Ticker = "MU" };
        var (events, theses) = Journal(thesis, ThesisEventType.Created);
        ThesisEvent? appended = null;
        events.Setup(r => r.AppendAsync(It.IsAny<ThesisEvent>(), It.IsAny<CancellationToken>()))
            .Callback<ThesisEvent, CancellationToken>((e, _) => appended = e)
            .Returns(Task.CompletedTask);

        await Job(events, theses, FixedCoinSymbolReader.None).ExecuteAsync();

        appended.Should().NotBeNull();
        appended!.EventType.Should().Be(ThesisEventType.Snapshot);
        appended.SubjectId.Should().Be(thesis.Id);
        appended.SubjectPrice.Should().Be(760.19m);
        appended.BenchmarkPrice.Should().Be(740.21m);
        appended.PricesPending.Should().BeFalse();
    }

    // Goal: a coin thesis reads its price under its dollar pair, not the fund that answers to its bare symbol.
    [Fact]
    public async Task ExecuteAsync_SnapshotsACoinThesis_AtItsDollarPair()
    {
        var thesis = new InvestmentThesis { UserId = UserId, Ticker = "ETH" };
        var (events, theses) = Journal(thesis, ThesisEventType.Created);
        ThesisEvent? appended = null;
        events.Setup(r => r.AppendAsync(It.IsAny<ThesisEvent>(), It.IsAny<CancellationToken>()))
            .Callback<ThesisEvent, CancellationToken>((e, _) => appended = e)
            .Returns(Task.CompletedTask);

        await Job(events, theses, new FixedCoinSymbolReader("ETH")).ExecuteAsync();

        appended.Should().NotBeNull();
        appended!.Ticker.Should().Be("ETH");
        appended.SubjectPrice.Should().Be(1569.32m);
        appended.BenchmarkPrice.Should().Be(740.21m);
        appended.PricesPending.Should().BeFalse();
    }

    // Goal: the CRYPTO umbrella thesis's events are priced on the measure the owner chose for it (BITW).
    [Fact]
    public async Task ExecuteAsync_SnapshotsAnUmbrellaThesis_AtItsStandIn()
    {
        var thesis = new InvestmentThesis { UserId = UserId, Ticker = "CRYPTO", PriceProxyTicker = "BITW" };
        var (events, theses) = Journal(thesis, ThesisEventType.Created);
        ThesisEvent? appended = null;
        events.Setup(r => r.AppendAsync(It.IsAny<ThesisEvent>(), It.IsAny<CancellationToken>()))
            .Callback<ThesisEvent, CancellationToken>((e, _) => appended = e)
            .Returns(Task.CompletedTask);

        await Job(events, theses, FixedCoinSymbolReader.None.WithPriceProxy("CRYPTO", "BITW")).ExecuteAsync();

        appended.Should().NotBeNull();
        appended!.Ticker.Should().Be("CRYPTO");
        appended.SubjectPrice.Should().Be(32.29m);
        appended.BenchmarkPrice.Should().Be(740.21m);
        appended.PricesPending.Should().BeFalse();
    }

    [Fact]
    public async Task ExecuteAsync_SkipsSnapshot_ForThesisWithTerminalEvent()
    {
        var thesis = new InvestmentThesis { UserId = UserId, Ticker = "MU" };
        var (events, theses) = Journal(thesis, ThesisEventType.Closed);

        await Job(events, theses, FixedCoinSymbolReader.None).ExecuteAsync();

        events.Verify(r => r.AppendAsync(It.IsAny<ThesisEvent>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_MaterializesRelativeTrackRecord_PerUserWithEvents_AndIsolatesFailures()
    {
        var failing = Guid.NewGuid();
        var healthy = Guid.NewGuid();

        var events = new Mock<IThesisEventRepository>();
        events.Setup(r => r.ListPendingUnscopedAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<ThesisEvent>)[]);
        events.Setup(r => r.GetUserIdsWithEventsUnscopedAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<Guid>)[failing, healthy]);

        var theses = NoTheses();

        var trackRecord = new Mock<IBenchmarkTrackRecordMaterializer>();
        trackRecord.Setup(t => t.MaterializeAsync(failing, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        await Job(events, theses, FixedCoinSymbolReader.None, trackRecord.Object).ExecuteAsync();

        trackRecord.Verify(t => t.MaterializeAsync(healthy, It.IsAny<CancellationToken>()), Times.Once);
    }

    private static ThesisTrackRecordSnapshotJob Job(
        Mock<IThesisEventRepository> events,
        Mock<IThesisRepository> theses,
        ICoinSymbolReader coins,
        IBenchmarkTrackRecordMaterializer? trackRecord = null)
        => new(
            events.Object, theses.Object, CoinPairReadings.MarketData(), coins,
            trackRecord ?? Mock.Of<IBenchmarkTrackRecordMaterializer>(), NullLogger<ThesisTrackRecordSnapshotJob>.Instance);

    private static ThesisEvent Pending(string ticker, DateTimeOffset at) => new()
    {
        UserId = UserId,
        SubjectType = ThesisSubjectType.Thesis,
        SubjectId = Guid.NewGuid(),
        Ticker = ticker,
        EventType = ThesisEventType.Snapshot,
        Timestamp = at,
        PricesPending = true,
    };

    private static Mock<IThesisRepository> NoTheses()
    {
        var theses = new Mock<IThesisRepository>();
        theses.Setup(r => r.GetUserIdsWithThesesUnscopedAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<Guid>)[]);
        return theses;
    }

    private static Mock<IThesisEventRepository> EventsWithPending(params ThesisEvent[] pending)
    {
        var events = new Mock<IThesisEventRepository>();
        events.Setup(r => r.ListPendingUnscopedAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<ThesisEvent>)pending);
        events.Setup(r => r.GetUserIdsWithEventsUnscopedAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<Guid>)[]);
        return events;
    }

    private static (Mock<IThesisEventRepository> Events, Mock<IThesisRepository> Theses) Journal(
        InvestmentThesis thesis, ThesisEventType lastEvent)
    {
        var events = new Mock<IThesisEventRepository>();
        events.Setup(r => r.ListPendingUnscopedAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<ThesisEvent>)[]);
        events.Setup(r => r.GetUserIdsWithEventsUnscopedAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<Guid>)[]);
        events.Setup(r => r.ListUnscopedAsync(UserId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<ThesisEvent>)[
                new ThesisEvent
                {
                    UserId = UserId,
                    SubjectId = thesis.Id,
                    SubjectType = ThesisSubjectType.Thesis,
                    Ticker = thesis.Ticker,
                    EventType = lastEvent,
                },
            ]);

        var theses = new Mock<IThesisRepository>();
        theses.Setup(r => r.GetUserIdsWithThesesUnscopedAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<Guid>)[UserId]);
        theses.Setup(r => r.ListUnscopedAsync(UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<InvestmentThesis>)[thesis]);
        return (events, theses);
    }
}
