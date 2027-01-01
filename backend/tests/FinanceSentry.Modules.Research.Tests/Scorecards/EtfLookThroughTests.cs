namespace FinanceSentry.Modules.Research.Tests.Scorecards;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Queries;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Application.Services.Etf;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FinanceSentry.Modules.Research.Infrastructure.Sources;
using FinanceSentry.Modules.Research.Tests.Opportunity;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;

/// <summary>
/// Issue #1324: an ETF's verdict by look-through of its top 10 holdings, through the real <see cref="ScorecardReader"/>:
/// each holding scored by the single-name rules, the fund's word from the ETF table, the basis published on the
/// scorecard, and the visible degradation when holdings are missing.
/// </summary>
public sealed class EtfLookThroughTests
{
    private const string Fund = "ETFX";

    private static readonly DateTimeOffset AsOf = new(2026, 11, 14, 8, 0, 0, TimeSpan.Zero);

    private static readonly string FixtureDir = Path.Combine(AppContext.BaseDirectory, "Unit", "Fixtures", "Yahoo");

    [Fact]
    public async Task AFundWithMostOfItsTopWeightReadingBuy_ReadsBuy_AndPublishesItsBasis()
    {
        var harness = new Harness(Strong(Fund));
        harness.Holdings(Fund, Ten(strong: 6));

        var card = await harness.ReadAsync(Fund);

        card.Verdict.Word.Should().Be(nameof(VerdictWord.Buy));
        card.Verdict.FiredRuleId.Should().Be(EtfVerdictRules.Buy);
        card.Verdict.RulesVersion.Should().Be(new VerdictOptions().EtfRulesVersion);
        card.Valuation.NotApplicable.Should().BeTrue();
        var basis = card.LookThrough!;
        basis.Status.Should().Be(ScorecardLookThrough.Complete);
        basis.Note.Should().BeNull();
        basis.Source.Should().Be(FundHoldingsSources.Yahoo);
        basis.AsOf.Should().Be(AsOf);
        basis.CoveredWeightPct.Should().Be(100m);
        basis.BuyWeightPct.Should().Be(60m);
        basis.BuyWeightSharePct.Should().Be(60m);
        basis.BuyWeightSharePctRequired.Should().Be(50m);
        basis.Holdings.Should().HaveCount(10);
        basis.Holdings.Take(6).Should().OnlyContain(h => h.Word == nameof(VerdictWord.StrongBuy));
        basis.Holdings.Skip(6).Should().OnlyContain(h => h.Word == nameof(VerdictWord.Avoid));
        card.Verdict.Reasons.Select(r => r.Axis).Should().Equal("LookThrough", "Timing");
    }

    [Fact]
    public async Task AFundWhoseTopWeightIsNotMostlyBuy_ReadsWait_AndSaysWhatWouldTurnItIntoBuy()
    {
        var harness = new Harness(Strong(Fund));
        harness.Holdings(Fund, Ten(strong: 5));

        var card = await harness.ReadAsync(Fund);

        card.Verdict.Word.Should().Be(nameof(VerdictWord.Wait));
        card.Verdict.FiredRuleId.Should().Be(EtfVerdictRules.Otherwise);
        card.LookThrough!.BuyWeightSharePct.Should().Be(50m);
        card.Verdict.TurnsBuyWhen.Should().Be("more than 50% of the top-10 weight reads BUY or better (reads 50%)");
    }

    [Fact]
    public async Task AFundWithABrokenChart_StillReadsBuy_WhenItsHoldingsReadBuy_AndSaysTheChartIsFalling()
    {
        var harness = new Harness(Weak(Fund));
        harness.Holdings(Fund, Ten(strong: 10));

        var card = await harness.ReadAsync(Fund);

        card.Verdict.Word.Should().Be(nameof(VerdictWord.Buy));
        card.Verdict.FiredRuleId.Should().Be(EtfVerdictRules.Buy);
        card.Timing!.Note.Should().Be(TimingNotes.Falling);
    }

    [Fact]
    public async Task AFundWhoseTopWeightMostlyReadsAvoid_ReadsAvoid()
    {
        var harness = new Harness(Strong(Fund));
        harness.Holdings(Fund, Ten(strong: 3));

        var card = await harness.ReadAsync(Fund);

        card.Verdict.Word.Should().Be(nameof(VerdictWord.Avoid));
        card.Verdict.FiredRuleId.Should().Be(EtfVerdictRules.Avoid);
        card.LookThrough!.AvoidWeightSharePct.Should().Be(70m);
        card.Verdict.Rules.Single(r => r.Id == EtfVerdictRules.Avoid).Conditions.Single().Subject
            .Should().EndWith("reading AVOID");
    }

    [Fact]
    public async Task WithoutHoldings_TheLookThroughIsVisiblyUnavailable_AndTheWordCannotReachBuy()
    {
        var harness = new Harness(Strong(Fund));
        harness.Holdings(Fund);

        var card = await harness.ReadAsync(Fund);

        card.Verdict.Word.Should().Be(nameof(VerdictWord.Wait));
        card.Verdict.FiredRuleId.Should().Be(EtfVerdictRules.Otherwise);
        var basis = card.LookThrough!;
        basis.Status.Should().Be(ScorecardLookThrough.Unavailable);
        basis.Holdings.Should().BeEmpty();
        basis.BuyWeightSharePct.Should().BeNull();
        basis.Note.Should().Be(EtfLookThroughReader.UnavailableNote);
        card.Verdict.Reasons.Single(r => r.Axis == "LookThrough").Status.Should().Be(nameof(VerdictReasonStatus.Missing));
        card.Verdict.Rules.Single(r => r.Id == EtfVerdictRules.Buy).Conditions
            .Single(c => c.Axis == nameof(VerdictAxis.LookThrough)).Actual.Should().BeNull();
    }

    [Fact]
    public async Task WithoutHoldings_AFundWithABrokenChart_ReadsWait_NotAvoid()
    {
        var harness = new Harness(Weak(Fund));
        harness.Holdings(Fund);

        var card = await harness.ReadAsync(Fund);

        card.Verdict.Word.Should().Be(nameof(VerdictWord.Wait));
        card.LookThrough!.Status.Should().Be(ScorecardLookThrough.Unavailable);
    }

    [Fact]
    public async Task AHoldingThatCannotBeScored_CountsAgainstTheFund_AndTheBasisSaysSo()
    {
        var harness = new Harness(Strong(Fund));
        harness.Holdings(Fund, Ten(strong: 10));
        harness.Throws("S4");
        harness.NoBusiness("S5");

        var card = await harness.ReadAsync(Fund);

        var basis = card.LookThrough!;
        basis.Status.Should().Be(ScorecardLookThrough.Partial);
        basis.Holdings.Single(h => h.Symbol == "S4").Word.Should().BeNull();
        basis.Holdings.Single(h => h.Symbol == "S5").Word.Should().Be(nameof(VerdictWord.Wait));
        basis.BuyWeightSharePct.Should().Be(80m);
        card.Verdict.Word.Should().Be(nameof(VerdictWord.Buy));
    }

    [Fact]
    public async Task AFundWithFewerThanTenListedHoldings_IsPartial()
    {
        var harness = new Harness(Strong(Fund));
        harness.Holdings(Fund, [new FundHolding("S1", "S1", 60m), new FundHolding("S2", "S2", 40m)]);

        var card = await harness.ReadAsync(Fund);

        card.LookThrough!.Status.Should().Be(ScorecardLookThrough.Partial);
        card.LookThrough.Note.Should().Be("Only 2 holdings were listed.");
        card.LookThrough.BuyWeightSharePct.Should().Be(100m);
    }

    // A fund's cash is not a holding that failed to score, whether the source lists it under a money-market symbol or
    // under no symbol at all: five BUY lines of 10% over the 90% outside cash is a BUY share of 55.6%, not 50%.
    [Theory]
    [InlineData("Cash")]
    [InlineData("Cash & Other")]
    [InlineData("USD CASH")]
    public async Task ALineWithoutASymbolNamedCash_IsReadAsCash_AndLeftOutOfBothShares(string name)
    {
        var harness = new Harness(Strong(Fund));
        harness.Holdings(Fund, [.. Ten(strong: 5).Take(9), new FundHolding(null, name, 10m)]);

        var card = await harness.ReadAsync(Fund);

        var basis = card.LookThrough!;
        basis.Holdings[^1].Should().Match<LookThroughHolding>(h => h.Symbol == null && h.Cash && h.Word == null);
        basis.CashWeightPct.Should().Be(10m);
        basis.BuyWeightSharePct.Should().Be(55.6m);
        basis.Status.Should().Be(ScorecardLookThrough.Complete);
        card.Verdict.Word.Should().Be(nameof(VerdictWord.Buy));
    }

    // SpaceX as the ERShares Private-Public Crossover ETF holds it: a private company, listed without a symbol.
    [Fact]
    public async Task ALineWithoutASymbolThatIsNotCash_CountsAgainstTheFund_WithoutBeingScored()
    {
        var harness = new Harness(Strong(Fund));
        harness.Holdings(Fund, [.. Ten(strong: 10).Take(9), new FundHolding(null, "Space Exploration Technologies Corp", 10m)]);

        var card = await harness.ReadAsync(Fund);

        card.LookThrough!.Holdings[^1].Should().Match<LookThroughHolding>(h => h.Word == null && !h.Cash);
        card.LookThrough.Status.Should().Be(ScorecardLookThrough.Partial);
        card.LookThrough.BuyWeightSharePct.Should().Be(90m);
    }

    [Fact]
    public async Task AHoldingThatIsItselfAFund_IsNotLookedThrough()
    {
        var harness = new Harness(Strong(Fund));
        harness.Holdings(Fund, Ten(strong: 10));
        harness.NotApplicable("S1");

        var card = await harness.ReadAsync(Fund);

        card.LookThrough!.Holdings[0].Word.Should().Be(nameof(VerdictWord.NotScored));
        card.LookThrough.Holdings[0].FiredRuleId.Should().Be(VerdictRules.OutsideUniverse);
        harness.HoldingsAsked.Should().Equal(Fund);
    }

    [Fact]
    public async Task ANonFund_KeepsItsNotScoredVerdict_WithoutALookThrough()
    {
        var harness = new Harness(Strong("BTC"));
        harness.NotAFund("BTC");

        var card = await harness.ReadAsync("BTC");

        card.Verdict.FiredRuleId.Should().Be(VerdictRules.OutsideUniverse);
        card.Verdict.Word.Should().Be(nameof(VerdictWord.NotScored));
        card.LookThrough.Should().BeNull();
    }

    [Fact]
    public async Task WhenTheSourceCannotTell_TheNameKeepsItsNotScoredVerdict()
    {
        var harness = new Harness(Strong(Fund));
        harness.Unknown(Fund);

        var card = await harness.ReadAsync(Fund);

        card.Verdict.FiredRuleId.Should().Be(VerdictRules.OutsideUniverse);
        card.LookThrough.Should().BeNull();
    }

    [Fact]
    public async Task WithLookThroughOff_NoHoldingsAreAsked()
    {
        var harness = new Harness(Strong(Fund));
        harness.Holdings(Fund, Ten(strong: 10));

        var card = await harness.ReadAsync(Fund, lookThrough: false);

        card.Verdict.FiredRuleId.Should().Be(VerdictRules.OutsideUniverse);
        card.LookThrough.Should().BeNull();
        harness.HoldingsAsked.Should().BeEmpty();
    }

    [Fact]
    public async Task AnEquity_NeverAsksForHoldings()
    {
        var harness = new Harness(Strong("MSFT"));
        harness.Equity("MSFT");

        var card = await harness.ReadAsync("MSFT");

        card.LookThrough.Should().BeNull();
        card.Verdict.FiredRuleId.Should().NotStartWith("etf_");
        card.Business!.Score.Should().BeGreaterThanOrEqualTo(70);
        harness.HoldingsAsked.Should().BeEmpty();
    }

    /// <summary>
    /// The Roundhill Memory ETF as Yahoo served it on 2026-12-31 (recorded topHoldings, quoteSummary and search responses):
    /// topHoldings lists Samsung Electronics and SK hynix under 005930.KQ and 000660.KQ, which quoteSummary types as
    /// MUTUALFUND stubs on KOSDAQ, and First American Government Obligations Fund (FGXXX), typed MONEYMARKET. Before the
    /// re-resolution all three read NOT SCORED and the fund's share was 0%.
    /// </summary>
    [Fact]
    public async Task Dram_ScoresSamsungAndSkHynixUnderTheirEquityListings_AndReadsTheMoneyMarketLineAsCash()
    {
        const string dram = "DRAM";
        var harness = new Harness(Strong(dram), RecordedSearch());
        harness.Holdings(dram, YahooFundHoldingsProvider.Parse(Recorded("DRAM-top-holdings-2026-12-31"), AsOf).Holdings);
        foreach (var symbol in new[] { "005930.KQ", "000660.KQ", "FGXXX", "005930.KS", "000660.KS" })
        {
            harness.RecordedValuation(
                YahooValuationDataService.Parse(Recorded($"quotesummary-valuation-{symbol}-2026-12-31"), symbol, AsOf)!);
        }

        var card = await harness.ReadAsync(dram);

        var basis = card.LookThrough!;
        basis.Holdings.Select(h => (h.Symbol, h.ListedSymbol, h.Cash)).Should().Equal(
            ("005930.KS", "005930.KQ", false), ("000660.KS", "000660.KQ", false), ("FGXXX", null, true));
        basis.Holdings.Take(2).Should().OnlyContain(h =>
            h.Word != null && h.Word != nameof(VerdictWord.NotScored) && h.FiredRuleId != VerdictRules.OutsideUniverse);
        basis.Holdings[2].Word.Should().BeNull();
        basis.CoveredWeightPct.Should().Be(43.24m);
        basis.CashWeightPct.Should().Be(9.57m);
        basis.Status.Should().Be(ScorecardLookThrough.Partial);
        basis.Note.Should().Be("Only 3 holdings were listed.");
        card.Verdict.Reasons.Single(r => r.Axis == "LookThrough").Text.Should().Contain("The source lists only 3 holdings");
    }

    [Fact]
    public async Task TheQueryHandler_ReadsAnEtfThroughItsHoldings()
    {
        var harness = new Harness(Strong(Fund));
        harness.Holdings(Fund, Ten(strong: 7));
        var handler = new GetScorecardQueryHandler(harness.Valuation.Object, harness.History.Object, new PeerForwardPeReader(harness.Valuation.Object), harness.Reader);

        var card = await handler.Handle(new GetScorecardQuery(" etfx "), CancellationToken.None);

        card.Symbol.Should().Be(Fund);
        card.Verdict.Word.Should().Be(nameof(VerdictWord.Buy));
        card.LookThrough!.Holdings.Should().HaveCount(10);
    }

    private static string Recorded(string name) => File.ReadAllText(Path.Combine(FixtureDir, $"{name}.json"));

    /// <summary>The real resolver over Yahoo search responses recorded on 2026-12-31, served by the query they answered.</summary>
    private static YahooHoldingListingResolver RecordedSearch()
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(YahooHoldingListingResolver.HttpClientName))
            .Returns(() => new HttpClient(new RecordedSearchHandler()));
        return new YahooHoldingListingResolver(
            factory.Object, new FakeTimeProvider(AsOf), NullLogger<YahooHoldingListingResolver>.Instance);
    }

    /// <summary>Ten equal-weight holdings: the first <paramref name="strong"/> chart strong (S1..), the rest broken (W..).</summary>
    private static List<FundHolding> Ten(int strong) =>
        Enumerable.Range(1, 10)
            .Select(i => new FundHolding(i <= strong ? $"S{i}" : $"W{i}", $"Holding {i}", 10m))
            .ToList();

    private static MarketStructureSnapshot Strong(string ticker) => Snapshot(ticker, 0.25m, 0.05m, 0m);

    private static MarketStructureSnapshot Weak(string ticker) => Snapshot(ticker, -0.25m, -0.5m, -5m);

    private static MarketStructureSnapshot Snapshot(string ticker, decimal rs, decimal extension, decimal zScore) =>
        new(ticker, new Dictionary<int, decimal?> { [63] = rs }, new Dictionary<int, decimal?> { [63] = rs },
            extension, zScore, 1m, 50m, 48m, false);

    private sealed class Harness
    {
        private readonly Dictionary<string, MarketStructureSnapshot?> structures = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, FundHoldingsLookup> funds = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> notApplicable = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> throwing = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> unreadBusiness = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, ValuationCurrentMetrics> recorded = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> asked = [];
        private readonly string fundSymbol;

        public Harness(MarketStructureSnapshot fundStructure, IHoldingListingResolver? listings = null)
        {
            fundSymbol = fundStructure.Ticker;
            structures[fundSymbol] = fundStructure;
            notApplicable.Add(fundSymbol);

            Valuation = new Mock<IValuationDataService>();
            Valuation.Setup(v => v.GetCurrentMetricsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string symbol, CancellationToken _) =>
                {
                    if (throwing.Contains(symbol))
                    {
                        throw new HttpRequestException("boom");
                    }

                    if (recorded.TryGetValue(symbol, out var metrics))
                    {
                        return metrics;
                    }

                    return new ValuationCurrentMetrics(
                        symbol, 100m, null, null, null, null, null, IsStale: false, NotApplicable: notApplicable.Contains(symbol), null, null);
                });
            Valuation.Setup(v => v.GetPeerSymbolsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync([]);
            History = new Mock<IValuationHistoryService>();
            History.Setup(h => h.GetTrailingPeHistoryAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new TrailingPeHistory(null, null));

            var source = new Mock<IFundHoldingsSource>();
            source.Setup(s => s.GetTopHoldingsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string symbol, CancellationToken _) =>
                {
                    asked.Add(symbol);
                    return funds.TryGetValue(symbol, out var lookup) ? lookup : FundHoldingsLookup.NotAFund;
                });

            var verdictOptions = Options.Create(new VerdictOptions());
            var opportunity = Options.Create(new OpportunityOptions());
            Reader = new ScorecardReader(
                new PerTickerStructureReader(structures),
                new FakeFundamentalsService(),
                new FakeMarketRegimeSource(),
                opportunity,
                verdictOptions,
                new EtfLookThroughReader(
                    source.Object,
                    new ScorecardValuationReader(Valuation.Object, History.Object, new PeerForwardPeReader(Valuation.Object)),
                    listings ?? Unresolving(),
                    NullLogger<EtfLookThroughReader>.Instance),
                new FixedBusinessReader(symbol => unreadBusiness.Contains(symbol) ? [] : symbol.StartsWith('W') ? WeakYears : SoundYears),
                new FixedFairValueReader());
        }

        public Mock<IValuationDataService> Valuation { get; }

        public Mock<IValuationHistoryService> History { get; }

        public ScorecardReader Reader { get; }

        public IReadOnlyList<string> HoldingsAsked => asked;

        public void Holdings(string fund, IReadOnlyList<FundHolding>? holdings = null)
        {
            var list = holdings ?? [];
            funds[fund] = new FundHoldingsLookup(
                FundKind.Fund, list, list.Count == 0 ? null : FundHoldingsSources.Yahoo, list.Count == 0 ? null : AsOf);

            foreach (var symbol in list.Select(h => h.Symbol).OfType<string>())
            {
                structures[symbol] = symbol.StartsWith('S') ? Strong(symbol) : Weak(symbol);
            }
        }

        public void NotAFund(string symbol) => funds[symbol] = FundHoldingsLookup.NotAFund;

        public void Unknown(string symbol) => funds[symbol] = FundHoldingsLookup.Unknown;

        public void Equity(string symbol) => notApplicable.Remove(symbol);

        public void NotApplicable(string symbol) => notApplicable.Add(symbol);

        public void Throws(string symbol) => throwing.Add(symbol);

        public void NoBusiness(string symbol) => unreadBusiness.Add(symbol);

        public void RecordedValuation(ValuationCurrentMetrics metrics) => recorded[metrics.Ticker] = metrics;

        private static IHoldingListingResolver Unresolving()
        {
            var listings = new Mock<IHoldingListingResolver>();
            listings.Setup(l => l.ResolveAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(HoldingListing.Unresolved);
            return listings.Object;
        }

        public async Task<ScorecardResult> ReadAsync(string symbol, bool lookThrough = true)
        {
            var (axis, sector, industry, peerForwardPes) = await new ScorecardValuationReader(
                    Valuation.Object, History.Object, new PeerForwardPeReader(Valuation.Object))
                .ReadAsync(symbol, CancellationToken.None);
            return await Reader.ReadAsync(
                symbol, axis, null, CancellationToken.None, sector, industry, peerForwardPes, lookThrough);
        }
    }

    // A steadily compounding company: sound margins, high return on capital, net cash, a flat share count.
    private static readonly IReadOnlyList<BusinessYear> SoundYears =
    [
        new(new DateOnly(2025, 12, 31), 1000m, 350m, 380m, 80m, 0.30m, 0.30m, -200m, 400m, 10m, 100m),
        new(new DateOnly(2024, 12, 31), 870m, 300m, 330m, 70m, 0.28m, 0.28m, -150m, 340m, 10m, 100m),
        new(new DateOnly(2023, 12, 31), 760m, 260m, 290m, 60m, 0.27m, 0.27m, -100m, 300m, 10m, 100m),
    ];

    // A shrinking company that burns cash, carries debt it cannot service and issues shares to stay afloat.
    private static readonly IReadOnlyList<BusinessYear> WeakYears =
    [
        new(new DateOnly(2025, 12, 31), 800m, -100m, -50m, 50m, -0.10m, -0.20m, 900m, 20m, 60m, 130m),
        new(new DateOnly(2024, 12, 31), 900m, -60m, -20m, 50m, -0.05m, -0.10m, 800m, 40m, 55m, 115m),
        new(new DateOnly(2023, 12, 31), 1000m, -10m, 20m, 50m, 0.00m, 0.00m, 700m, 80m, 50m, 100m),
    ];

    private sealed class FixedBusinessReader(Func<string, IReadOnlyList<BusinessYear>> years) : IBusinessInputsReader
    {
        public Task<IReadOnlyList<BusinessYear>> ReadAsync(string symbol, CancellationToken ct) => Task.FromResult(years(symbol));
    }

    // Price 100 against a DCF range of 140 to 170 and a peer value of 150: Cheap.
    private sealed class FixedFairValueReader : IFairValueReader
    {
        public Task<FairValueRead> ReadAsync(string symbol, CancellationToken ct) =>
            Task.FromResult(new FairValueRead(140m, 170m, "USD", 150m, "USD"));
    }

    private sealed class RecordedSearchHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query)["q"];
            var path = Path.Combine(FixtureDir, $"search-{query}-2026-12-31.json");
            return Task.FromResult(File.Exists(path)
                ? new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(File.ReadAllText(path)) }
                : new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
        }
    }

    private sealed class PerTickerStructureReader(IReadOnlyDictionary<string, MarketStructureSnapshot?> structures)
        : IMarketStructureReader
    {
        public Task<MarketStructureSnapshot?> GetStructureAsync(string ticker, CancellationToken ct = default) =>
            Task.FromResult(structures.TryGetValue(ticker, out var snapshot) ? snapshot : null);

        public Task<IReadOnlyList<PairwiseCorrelation>> GetPairwiseCorrelationsAsync(
            IReadOnlyCollection<string> tickers, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PairwiseCorrelation>>([]);

        public Task<IReadOnlyList<UniverseStructureEntry>> GetUniverseStructuresAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<UniverseStructureEntry>>([]);
    }
}
