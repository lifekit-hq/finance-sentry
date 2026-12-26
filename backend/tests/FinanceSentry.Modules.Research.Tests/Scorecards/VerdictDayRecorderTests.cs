namespace FinanceSentry.Modules.Research.Tests.Scorecards;

using System.Text.Json;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Queries;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain.Repositories;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

/// <summary>
/// The daily verdict record (FIS-77 plan: one row per held or watchlist share per day with the word, the rule and the
/// readings): which shares it reads, that a coin is skipped, that a share which cannot be read never blocks the rest, and what
/// a stored row holds.
/// </summary>
public sealed class VerdictDayRecorderTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly DateTimeOffset At = new(2026, 12, 15, 2, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task RecordsEveryHeldAndWatchedShare_OnceEach_WithItsOrigin_AndSkipsCoins()
    {
        var harness = new Harness();
        harness.Held("MSFT", "STK");
        harness.Held("AAPL", "STK");
        harness.Held("USD", "CASH");
        harness.Held("Inzhur Residential Income Fund", "REIT");
        harness.Held("BTC", "STK");
        harness.Watched("AAPL", "NVDA", "ETH");
        harness.Coins("BTC", "ETH");

        var (recorded, failed) = await harness.Recorder.RecordUserAsync(Owner, At);

        recorded.Should().Be(3);
        failed.Should().Be(0);
        harness.Saved.Select(r => (r.Ticker, r.Origin)).Should().Equal(("AAPL", "held,watched"), ("MSFT", "held"), ("NVDA", "watched"));
        harness.Saved.Should().OnlyContain(r => r.AsOf == new DateOnly(2026, 12, 15) && r.UserId == Owner);
    }

    [Fact]
    public async Task AShareThatCannotBeRead_IsCounted_AndTheOthersAreStillSaved()
    {
        var harness = new Harness();
        harness.Held("MSFT", "STK");
        harness.Held("BAD", "STK");
        harness.Held("NVDA", "STK");
        harness.Fails("BAD");

        var (recorded, failed) = await harness.Recorder.RecordUserAsync(Owner, At);

        recorded.Should().Be(2);
        failed.Should().Be(1);
        harness.Saved.Select(r => r.Ticker).Should().Equal("MSFT", "NVDA");
    }

    [Fact]
    public async Task TheRunEndsFailed_WhenAnyShareCouldNotBeRecorded_AfterTheRestWereSaved()
    {
        var harness = new Harness();
        harness.Held("MSFT", "STK");
        harness.Held("BAD", "STK");
        harness.Fails("BAD");

        var run = () => harness.Recorder.RecordAllAsync(At);

        await run.Should().ThrowAsync<InvalidOperationException>().WithMessage("1 verdict(s) could not be recorded*");
        harness.Saved.Select(r => r.Ticker).Should().Equal("MSFT");
    }

    [Fact]
    public void AStoredRow_HoldsTheWordTheRuleAndTheReadings()
    {
        var card = Card();

        var row = VerdictDayRecorder.ToRow(Owner, "MSFT", new DateOnly(2026, 12, 15), "held", card, At);

        row.Word.Should().Be("Wait");
        row.RuleId.Should().Be(VerdictRules.Rich);
        row.RulesVersion.Should().Be(3);
        row.BusinessScore.Should().Be(78);
        row.PriceTag.Should().Be("Rich");
        using var readings = JsonDocument.Parse(row.Readings);
        readings.RootElement.GetProperty("business").GetProperty("score").GetInt32().Should().Be(78);
        readings.RootElement.GetProperty("priceTag").GetProperty("turnsBuyBelow").GetDecimal().Should().Be(204m);
        readings.RootElement.GetProperty("timing").GetProperty("note").GetString().Should().Be(TimingNotes.Steady);
        readings.RootElement.GetProperty("waitReason").GetString().Should().Be(WaitReasons.Rich);
    }

    private static ScorecardResult Card()
    {
        var verdict = VerdictRules.Evaluate(
            new VerdictInputs(
                false,
                new BusinessReading(78, [], 3, null, null),
                new PriceTagReading(
                    PriceTagClass.Rich, PriceTagBases.DcfAndPeers, 260m, 140m, 170m, 140m, 170m, 150m, null, 204m, "USD", "price 260 against fair value 140 to 170"),
                new TimingReading(60, "Normal", TimingNotes.Steady, "steady")),
            new VerdictOptions());
        return new ScorecardResult(
            "MSFT",
            At,
            1,
            new ScorecardStructureAxis(60, 60, 0, [], null, null, null, new Dictionary<int, decimal?>(), new Dictionary<int, decimal?>(), null, null, null, null, null, null, []),
            new ScorecardFundamentalsAxis(72, null, null, null, null, null, []),
            new ScorecardCrowdingAxis("Normal", null, null, 0m, 0m, 0m, null),
            ScorecardValuationAxis.Unavailable,
            VerdictDto.From(verdict, VerdictDto.AdjustedBasis),
            Business: ScorecardBusinessAxis.From(new BusinessReading(78, [], 3, null, null)),
            PriceTag: ScorecardPriceTagAxis.From(verdict.Readings!.PriceTag),
            Timing: ScorecardTimingAxis.From(verdict.Readings.Timing));
    }

    private sealed class Harness
    {
        private readonly List<BrokerageHoldingSummary> held = [];
        private readonly List<string> watched = [];
        private readonly HashSet<string> coins = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> failing = new(StringComparer.OrdinalIgnoreCase);

        public Harness()
        {
            var holdings = new Mock<IBrokerageHoldingsReader>();
            holdings.Setup(h => h.GetHoldingsAsync(Owner, It.IsAny<CancellationToken>())).ReturnsAsync(() => held);
            var watchlist = new Mock<IWatchlistReader>();
            watchlist.Setup(w => w.ListTickersAsync(Owner, It.IsAny<CancellationToken>())).ReturnsAsync(() => watched);
            var coinReader = new Mock<ICoinSymbolReader>();
            coinReader.Setup(c => c.ReadAsync(Owner, It.IsAny<CancellationToken>())).ReturnsAsync(() => coins);
            var banking = new Mock<IBankingTotalsReader>();
            banking.Setup(b => b.GetActiveUserIdsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([Owner]);
            var users = new Mock<ICoverageUniverseUsers>();
            users.Setup(u => u.ListUserIdsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
            var scorecard = new Mock<IQueryHandler<GetScorecardQuery, ScorecardResult>>();
            scorecard.Setup(s => s.Handle(It.IsAny<GetScorecardQuery>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((GetScorecardQuery q, CancellationToken _) =>
                    failing.Contains(q.Symbol) ? throw new InvalidOperationException("source down") : Card() with { Symbol = q.Symbol });
            var repository = new Mock<IVerdictDayRepository>();
            repository.Setup(r => r.UpsertUnscopedAsync(It.IsAny<VerdictDay>(), It.IsAny<CancellationToken>()))
                .Callback((VerdictDay row, CancellationToken _) => Saved.Add(row))
                .Returns(Task.CompletedTask);

            Recorder = new VerdictDayRecorder(
                banking.Object, users.Object, holdings.Object, watchlist.Object, coinReader.Object, scorecard.Object, repository.Object,
                NullLogger<VerdictDayRecorder>.Instance);
        }

        public VerdictDayRecorder Recorder { get; }

        public List<VerdictDay> Saved { get; } = [];

        public void Held(string symbol, string type) => held.Add(new BrokerageHoldingSummary(symbol, type, 1m, 100m, At.UtcDateTime, "ibkr"));

        public void Watched(params string[] symbols) => watched.AddRange(symbols);

        public void Coins(params string[] symbols) => coins.UnionWith(symbols);

        public void Fails(string symbol) => failing.Add(symbol);
    }
}
