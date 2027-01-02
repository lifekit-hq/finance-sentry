namespace FinanceSentry.Modules.Research.Tests.Scorecards;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Queries;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

/// <summary>The batch read behind the Accounts chips: one call, the single read's word per symbol, nothing else.</summary>
public sealed class GetScorecardVerdictsQueryTests
{
    [Fact]
    public async Task Handle_ReadsEachDistinctSymbolOnceThroughTheSingleScorecardRead()
    {
        var single = SingleRead(("AAA", 78), ("BBB", 9));

        var result = await HandlerFor(single).Handle(
            new GetScorecardVerdictsQuery([" aaa ", "BBB", "AAA", ""]), CancellationToken.None);

        result.Select(r => (r.Symbol, r.Word)).Should().Equal(("AAA", "Buy"), ("BBB", "Avoid"));
        result[1].FiredRuleId.Should().Be(VerdictRules.WeakBusiness);
        single.Verify(h => h.Handle(It.IsAny<GetScorecardQuery>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task Handle_ReportsASymbolThatCannotBeReadAsAnUnreadableGap_AndKeepsTheRest()
    {
        var single = SingleRead(("AAA", 78));
        single.Setup(h => h.Handle(It.Is<GetScorecardQuery>(q => q.Symbol == "BAD"), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("source down"));

        var result = await HandlerFor(single).Handle(new GetScorecardVerdictsQuery(["BAD", "AAA"]), CancellationToken.None);

        result.Select(r => r.Symbol).Should().Equal("BAD", "AAA");
        result[0].Word.Should().BeNull();
        result[0].GapReason.Should().Be(ScorecardGapReason.Unreadable, "the chip says why instead of vanishing");
        result[1].Word.Should().Be("Buy");
        result[1].GapReason.Should().BeNull();
    }

    [Fact]
    public async Task Handle_CapsTheBatch()
    {
        var single = new Mock<IQueryHandler<GetScorecardQuery, ScorecardResult>>();
        single.Setup(h => h.Handle(It.IsAny<GetScorecardQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((GetScorecardQuery q, CancellationToken _) => Card(q.Symbol, 78));
        var symbols = Enumerable.Range(0, GetScorecardVerdictsQuery.MaxSymbols + 20).Select(i => $"S{i}").ToList();

        var result = await HandlerFor(single).Handle(new GetScorecardVerdictsQuery(symbols), CancellationToken.None);

        result.Should().HaveCount(GetScorecardVerdictsQuery.MaxSymbols);
    }

    [Fact]
    public async Task Handle_ReturnsOnlyTheWordAndWhatTurnsItBuy_NotTheReasonsOrTheRuleTable()
    {
        var result = await HandlerFor(SingleRead(("AAA", 78))).Handle(
            new GetScorecardVerdictsQuery(["AAA"]), CancellationToken.None);

        typeof(ScorecardVerdictSummary).GetProperties().Select(p => p.Name)
            .Should().BeEquivalentTo("Symbol", "Word", "FiredRuleId", "TurnsBuyWhen", "WaitReasonLabel", "GapReason");
        result.Should().ContainSingle();
    }

    [Fact]
    public async Task Handle_CarriesTheSingleReadsTurnsBuyLine_AndNothingWhereThereIsNoBarToName()
    {
        var single = SingleRead(("AAA", 78), ("BBB", 9));

        var result = await HandlerFor(single).Handle(new GetScorecardVerdictsQuery(["AAA", "BBB"]), CancellationToken.None);

        result[0].TurnsBuyWhen.Should().BeNull("a BUY has no bar left to clear");
        result[1].TurnsBuyWhen.Should().Be(Card("BBB", 9).Verdict.TurnsBuyWhen).And.NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Handle_ReadsTheSymbolsSideBySide_EachInAScopeOfItsOwn_AtMostTheCapAtOnce()
    {
        var symbols = Enumerable.Range(0, GetScorecardVerdictsQuery.MaxConcurrentReads * 2).Select(i => $"S{i}").ToList();
        var reads = new OverlappingReads(GetScorecardVerdictsQuery.MaxConcurrentReads);
        var services = new ServiceCollection();
        services.AddScoped<IQueryHandler<GetScorecardQuery, ScorecardResult>>(_ => new OverlappingRead(reads));

        var result = await new GetScorecardVerdictsQueryHandler(
                services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
                NullLogger<GetScorecardVerdictsQueryHandler>.Instance)
            .Handle(new GetScorecardVerdictsQuery(symbols), CancellationToken.None);

        result.Select(r => r.Symbol).Should().Equal(symbols, "rows keep the order the symbols were asked in");
        result.Should().OnlyContain(r => r.GapReason == null, "each read saw the others start beside it");
        reads.MostAtOnce.Should().Be(GetScorecardVerdictsQuery.MaxConcurrentReads);
        reads.Handlers.Should().HaveCount(symbols.Count, "a scope's DbContext takes one operation at a time");
    }

    private static GetScorecardVerdictsQueryHandler HandlerFor(Mock<IQueryHandler<GetScorecardQuery, ScorecardResult>> single)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => single.Object);
        return new(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            NullLogger<GetScorecardVerdictsQueryHandler>.Instance);
    }

    private static Mock<IQueryHandler<GetScorecardQuery, ScorecardResult>> SingleRead(params (string Symbol, int Structure)[] cards)
    {
        var single = new Mock<IQueryHandler<GetScorecardQuery, ScorecardResult>>();
        foreach (var (symbol, structure) in cards)
        {
            single.Setup(h => h.Handle(It.Is<GetScorecardQuery>(q => q.Symbol == symbol), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Card(symbol, structure));
        }

        return single;
    }

    private static ScorecardResult Card(string symbol, int structure)
    {
        var verdict = VerdictRules.Evaluate(
            new VerdictInputs(
                false,
                new BusinessReading(structure, [], 3, null, null),
                new PriceTagReading(PriceTagClass.Fair, PriceTagBases.DcfAndPeers, 100m, 90m, 120m, 90m, 120m, 100m, null, null, "USD", "price 100 sits inside the range 90 to 120"),
                new TimingReading(structure, "Normal", TimingNotes.Steady, "steady")),
            new VerdictOptions());
        return new ScorecardResult(
            symbol,
            DateTimeOffset.UtcNow,
            1,
            new ScorecardStructureAxis(structure, structure, 0, [], null, null, null, new Dictionary<int, decimal?>(), new Dictionary<int, decimal?>(), null, null, null, null, null, null, []),
            new ScorecardFundamentalsAxis(72, null, null, null, null, null, []),
            new ScorecardCrowdingAxis("Normal", null, null, 0m, 0m, 0m, null),
            ScorecardValuationAxis.Unavailable,
            VerdictDto.From(verdict, VerdictDto.AdjustedBasis));
    }

    /// <summary>
    /// Counts the reads in flight. The first reads wait until <c>cap</c> of them are in flight at once, so reads run one
    /// after another time out and come back as gaps.
    /// </summary>
    private sealed class OverlappingReads(int cap)
    {
        private readonly TaskCompletionSource allStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Lock gate = new();
        private int inFlight;

        public int MostAtOnce { get; private set; }

        public HashSet<OverlappingRead> Handlers { get; } = [];

        public async Task<ScorecardResult> ReadAsync(OverlappingRead handler, string symbol, CancellationToken ct)
        {
            lock (gate)
            {
                Handlers.Add(handler);
                MostAtOnce = Math.Max(MostAtOnce, ++inFlight);
                if (inFlight == cap)
                {
                    allStarted.TrySetResult();
                }
            }

            try
            {
                await allStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
                return Card(symbol, 78);
            }
            finally
            {
                lock (gate)
                {
                    inFlight--;
                }
            }
        }
    }

    private sealed class OverlappingRead(OverlappingReads reads) : IQueryHandler<GetScorecardQuery, ScorecardResult>
    {
        public Task<ScorecardResult> Handle(GetScorecardQuery query, CancellationToken ct) => reads.ReadAsync(this, query.Symbol, ct);
    }
}
