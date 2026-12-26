namespace FinanceSentry.Modules.Research.Tests.Unit;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Domain;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Infrastructure.Fx;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Queries;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Application.Services.Fundamentals;
using FinanceSentry.Modules.Research.Domain.Ports;
using FinanceSentry.Modules.Research.Domain.Repositories;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

public class GetAssetDossierValuationTests
{
    private const string Symbol = "BTC";

    private static readonly AnalystActionsResult Analysts = new(
        [], "inUniverse", DateTimeOffset.UtcNow, []);

    [Fact]
    public async Task CryptoHolding_DropsTheValuationAndTheAnalystsEvenWhenTheSourcesAnswer()
    {
        var analystHandler = new Mock<IQueryHandler<GetAnalystActionsQuery, AnalystActionsResult>>();
        analystHandler
            .Setup(h => h.Handle(It.IsAny<GetAnalystActionsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Analysts);

        var dossier = await HandleAsync(
            Held(AssetClassNormalizer.Crypto), Valuation(notApplicable: false), analystHandler);

        dossier.Valuation!.NotApplicable.Should().BeTrue();
        dossier.Valuation.Price.Should().BeNull();
        dossier.Analysts.Should().BeNull();
        dossier.Scorecard!.Verdict.Word.Should().Be(nameof(VerdictWord.NotScored));
        dossier.Scorecard.Verdict.FiredRuleId.Should().Be(VerdictRules.OutsideUniverse);
        analystHandler.Verify(
            h => h.Handle(It.IsAny<GetAnalystActionsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CryptoHolding_ScorecardCarriesNoSectorOrIndustryEvenWhenTheSourceReturnedOne()
    {
        var withProfile = Valuation(notApplicable: false) with { Sector = "Technology", Industry = "Software" };

        var dossier = await HandleAsync(
            Held(AssetClassNormalizer.Crypto), withProfile, new Mock<IQueryHandler<GetAnalystActionsQuery, AnalystActionsResult>>());

        dossier.Scorecard.Should().NotBeNull();
        dossier.Scorecard!.Sector.Should().BeNull();
        dossier.Scorecard.Industry.Should().BeNull();
    }

    [Fact]
    public async Task UnheldNotApplicableSymbol_KeepsOnlyTheNotApplicableMarker()
    {
        var analystHandler = new Mock<IQueryHandler<GetAnalystActionsQuery, AnalystActionsResult>>();
        analystHandler
            .Setup(h => h.Handle(It.IsAny<GetAnalystActionsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Analysts);

        var dossier = await HandleAsync(null, ValuationSnapshotResult.ForNonEquity(Symbol), analystHandler);

        dossier.Valuation.Should().NotBeNull();
        dossier.Valuation!.NotApplicable.Should().BeTrue();
        dossier.Analysts.Should().BeNull();
        dossier.Scorecard!.Verdict.FiredRuleId.Should().Be(VerdictRules.OutsideUniverse);
    }

    // Goal (FIS-47): the dossier treats a coin the owner's crypto venues recorded as a coin once it is sold. The price
    // source reads the bare SOL as an equity with no name and no price (quoteSummary, 2026-12-25), so a sold SOL drew the
    // company layout and read analysts for a security that is not the coin.
    [Fact]
    public async Task SoldCoin_GetsTheCryptoLayout_NotTheListedSecuritySharingItsSymbol()
    {
        var analystHandler = new Mock<IQueryHandler<GetAnalystActionsQuery, AnalystActionsResult>>();
        analystHandler
            .Setup(h => h.Handle(It.IsAny<GetAnalystActionsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Analysts);
        var bareSol = new ValuationSnapshotResult(
            "SOL",
            NotApplicable: false,
            Price: null,
            IsStale: false,
            new ValuationMetricsDto(new MetricValue(null), new MetricValue(null), new MetricValue(null), new MetricValue(null)),
            ConsensusTarget: null,
            ImpliedUpsidePct: null,
            PeerSet: null,
            Sources: ["yahoo:quoteSummary"],
            RetrievedAt: DateTimeOffset.UtcNow);

        var dossier = await HandleAsync(null, bareSol, analystHandler, "SOL", new FixedCoinSymbolReader("SOL"));

        dossier.Valuation!.NotApplicable.Should().BeTrue();
        dossier.Analysts.Should().BeNull();
        analystHandler.Verify(
            h => h.Handle(It.IsAny<GetAnalystActionsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // Goal (FIS-47): a sold coin's dossier quotes the coin under its dollar pair. The bare ETH is the Grayscale Ethereum
    // Mini Trust ETF, so its year read 13.66 to 15.02 instead of the coin's 1383.4368 to 1569.3199 (CoinPairReadings).
    [Fact]
    public async Task SoldCoin_ReadsItsYearOfClosesUnderItsDollarPair()
    {
        var dossier = await HandleAsync(
            null, ValuationSnapshotResult.ForNonEquity("ETH"), new Mock<IQueryHandler<GetAnalystActionsQuery, AnalystActionsResult>>(),
            "ETH", new FixedCoinSymbolReader("ETH"), CoinPairReadings.PriceHistorySource());

        dossier.Performance!.LastClose.Should().Be(1569.3199m);
        dossier.Performance.YearChangePct.Should().Be(13.4m);
    }

    [Fact]
    public async Task EquityHolding_KeepsTheValuationAndTheAnalysts()
    {
        var analystHandler = new Mock<IQueryHandler<GetAnalystActionsQuery, AnalystActionsResult>>();
        analystHandler
            .Setup(h => h.Handle(It.IsAny<GetAnalystActionsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Analysts);

        var dossier = await HandleAsync(Held("Equities"), Valuation(notApplicable: false), analystHandler);

        dossier.Valuation.Should().NotBeNull();
        dossier.Valuation!.NotApplicable.Should().BeFalse();
        dossier.Analysts.Should().NotBeNull();
    }

    [Fact]
    public async Task EquityHolding_ScorecardGetsThePeerForwardPeFromTheValuationItAlreadyRead()
    {
        var analystHandler = new Mock<IQueryHandler<GetAnalystActionsQuery, AnalystActionsResult>>();
        analystHandler
            .Setup(h => h.Handle(It.IsAny<GetAnalystActionsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Analysts);
        var withPeers = Valuation(notApplicable: false) with
        {
            Metrics = new ValuationMetricsDto(new MetricValue(20m), new MetricValue(18m), new MetricValue(null), new MetricValue(null)),
            PeerSet = new ValuationPeerSet("default", [new("A", 20m, null), new("B", 24m, null), new("C", 30m, null)]),
        };

        var dossier = await HandleAsync(Held("Equities"), withPeers, analystHandler);

        // No five-year history in this fixture, so the peer lens rides beside the verdict as a fact: 18 against a median of 24.
        // No rule reads it (rules v3 take the price tag from the DCF and peer fair-value range), and this fixture has none.
        dossier.Scorecard!.Valuation.PeerForwardPeMedian.Should().Be(24m);
        dossier.Scorecard.Valuation.PeerPremiumPct.Should().Be(-25.0m);
        dossier.Scorecard.Valuation.PriceLens.Should().Be(PriceLenses.Peers);
        dossier.Scorecard.Verdict.PriceLens.Should().BeNull();
    }

    [Theory]
    [InlineData("GBp", "GBP")]
    [InlineData("GBX", "GBP")]
    [InlineData("ZAc", "ZAR")]
    [InlineData("ILA", "ILS")]
    public async Task MinorUnitQuotedEquity_ShowsTheValuationInMajorUnits(string quoted, string major)
    {
        var raw = Valuation(notApplicable: false) with
        {
            Price = 1000m,
            ConsensusTarget = 1200m,
            ImpliedUpsidePct = 20m,
            TargetLow = 900m,
            TargetHigh = 1500m,
            Currency = quoted,
        };

        var dossier = await HandleAsync(Held("Equities"), raw, new Mock<IQueryHandler<GetAnalystActionsQuery, AnalystActionsResult>>());

        dossier.Valuation.Should().NotBeNull();
        dossier.Valuation!.Currency.Should().Be(major);
        dossier.Valuation.Price.Should().Be(10m);
        dossier.Valuation.ConsensusTarget.Should().Be(12m);
        dossier.Valuation.TargetLow.Should().Be(9m);
        dossier.Valuation.TargetHigh.Should().Be(15m);
        dossier.Valuation.ImpliedUpsidePct.Should().Be(20m);
    }

    [Fact]
    public async Task MajorCurrencyEquity_KeepsTheValuationFiguresUnscaled()
    {
        var dossier = await HandleAsync(
            Held("Equities"), Valuation(notApplicable: false), new Mock<IQueryHandler<GetAnalystActionsQuery, AnalystActionsResult>>());

        dossier.Valuation!.Currency.Should().Be("USD");
        dossier.Valuation.Price.Should().Be(150m);
        dossier.Valuation.ConsensusTarget.Should().Be(180m);
    }

    private static BookFigurePosition Held(string assetClass) =>
        new(Symbol, assetClass, 1m, 100m, 150m, "binance");

    private static ValuationSnapshotResult Valuation(bool notApplicable) => new(
        Symbol,
        notApplicable,
        Price: 150m,
        IsStale: false,
        new ValuationMetricsDto(new MetricValue(20m), new MetricValue(18m), new MetricValue(null), new MetricValue(null)),
        ConsensusTarget: 180m,
        ImpliedUpsidePct: 20m,
        PeerSet: null,
        Sources: [],
        RetrievedAt: DateTimeOffset.UtcNow,
        TargetLow: 140m,
        TargetHigh: 200m,
        AnalystCount: 10,
        Currency: "USD");

    private static Task<AssetDossierResult> HandleAsync(
        BookFigurePosition? position,
        ValuationSnapshotResult valuation,
        Mock<IQueryHandler<GetAnalystActionsQuery, AnalystActionsResult>> analystHandler,
        string symbol = Symbol,
        ICoinSymbolReader? coins = null,
        IPriceHistoryService? priceHistory = null)
    {
        var book = new Mock<IBookFiguresService>();
        book.Setup(b => b.ReadAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BookFigures.Empty with { Positions = position is null ? [] : [position] });

        var valuationHandler = new Mock<IQueryHandler<GetValuationSnapshotQuery, ValuationSnapshotResult>>();
        valuationHandler
            .Setup(h => h.Handle(It.IsAny<GetValuationSnapshotQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(valuation);

        var noFacts = new Mock<IFundamentalsService>();
        noFacts.Setup(f => f.GetFundamentalsAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string ticker, int _, CancellationToken _) => FakeFundamentalsService.ResultFor(ticker, []));

        var handler = new GetAssetDossierQueryHandler(
            book.Object,
            Mock.Of<IHoldingTaxLotsReader>(),
            Mock.Of<IAssetSignalReader>(),
            Mock.Of<IQueryHandler<GetThesesQuery, IReadOnlyList<ThesisDto>>>(),
            valuationHandler.Object,
            analystHandler.Object,
            Mock.Of<IQueryHandler<GetNewsForTickerQuery, IReadOnlyList<NewsArticleDto>>>(),
            Mock.Of<IQueryHandler<GetEarningsCalendarQuery, IReadOnlyList<EarningsEventDto>>>(),
            Mock.Of<IPositionCapSource>(),
            priceHistory ?? Mock.Of<IPriceHistoryService>(),
            noFacts.Object,
            Mock.Of<IAssetPriceTargetRepository>(),
            Mock.Of<IRecommendationRepository>(),
            new PositionReturnsReader(Mock.Of<IPositionLedgerSource>(), Mock.Of<IHistoricalExchangeRateService>()),
            new DisposalTaxContextReader(Mock.Of<IInstrumentTaxRegimeSource>(), Mock.Of<IHistoricalExchangeRateService>()),
            new ScorecardReader(
                Mock.Of<IMarketStructureReader>(),
                noFacts.Object,
                Mock.Of<IMarketRegimeSource>(),
                Options.Create(new OpportunityOptions()),
                Options.Create(new VerdictOptions())),
            coins ?? FixedCoinSymbolReader.None,
            TimeProvider.System,
            NullLogger<GetAssetDossierQueryHandler>.Instance);

        return handler.Handle(new GetAssetDossierQuery(Guid.NewGuid(), symbol), CancellationToken.None);
    }
}
