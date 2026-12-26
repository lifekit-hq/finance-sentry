namespace FinanceSentry.Modules.Research.Tests.Scorecards;

using System.Text.Json;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Queries;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Application.Services.Fundamentals;
using FinanceSentry.Modules.Research.Domain.Opportunity;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FinanceSentry.Modules.Research.Tests.Opportunity;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

public sealed class ScorecardReaderTests
{
    private static readonly OpportunityOptions Opportunity = new();
    private static readonly VerdictOptions VerdictTable = new();
    private static readonly DateTimeOffset Now = new(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);

    private static readonly ScorecardValuationAxis FairValuation =
        ScorecardValuationAxis.From(26m, 24m, 5, 22m, 100m, 120m, "USD", false);

    // A steadily compounding company: 15% revenue growth, strong margins, high return on capital, net cash, a flat share count.
    private static readonly BusinessInputs SoundBusiness = new(
        [
            new BusinessYear(new DateOnly(2025, 12, 31), 1000m, 350m, 380m, 80m, 0.30m, 0.30m, -200m, 400m, 10m, 100m),
            new BusinessYear(new DateOnly(2024, 12, 31), 870m, 300m, 330m, 70m, 0.28m, 0.28m, -150m, 340m, 10m, 100m),
            new BusinessYear(new DateOnly(2023, 12, 31), 760m, 260m, 290m, 60m, 0.27m, 0.27m, -100m, 300m, 10m, 100m),
        ],
        false, 0.15m, 0.15m, 0.60m, 0.01m);

    // Price 100 against a DCF range of 140 to 170 and a peer value of 150: below 0.8 times the low end of 140.
    private static readonly FairValueRead CheapFairValue = new(140m, 170m, "USD", 150m, "USD");

    // Price 100 against a DCF range of 90 to 120: inside it.
    private static readonly FairValueRead FairFairValue = new(90m, 120m, "USD", 100m, "USD");

    // Price 100 against a DCF range of 60 to 70 and a peer value of 65: above 1.2 times the high end of 70.
    private static readonly FairValueRead RichFairValue = new(60m, 70m, "USD", 65m, "USD");

    [Fact]
    public void Build_LeavesCrowdingUnknown_WhenThereIsNoExtension()
    {
        var composed = Composed(raw: 80, adjusted: 80, fundamentals: 75, extension: null);

        var result = ScorecardReader.Build("MSFT", composed, FairValuation, Opportunity, VerdictTable, Now, business: SoundBusiness, fairValue: FairFairValue);

        // The classifier says Normal for a missing extension; the scorecard must not (FR-008).
        composed.Crowding.Should().Be(CrowdingClass.Normal);
        result.Crowding.Class.Should().BeNull();
        result.Crowding.NotEvaluableReason.Should().Be(ScorecardReader.NoExtensionData);
        result.Verdict.FiredRuleId.Should().Be(VerdictRules.Buy);
    }

    [Fact]
    public void Build_CarriesTheCompanyProfile_AsFactsBesideTheAxes()
    {
        var composed = Composed(80, 80, 75, extension: 0.10m);

        var withProfile = ScorecardReader.Build("MSFT", composed, FairValuation, Opportunity, VerdictTable, Now, "Technology", "Software - Infrastructure");
        var without = ScorecardReader.Build("MSFT", composed, FairValuation, Opportunity, VerdictTable, Now);

        withProfile.Sector.Should().Be("Technology");
        withProfile.Industry.Should().Be("Software - Infrastructure");
        without.Sector.Should().BeNull();
        without.Industry.Should().BeNull();
        withProfile.Verdict.Should().BeEquivalentTo(without.Verdict);
    }

    [Fact]
    public void Build_PublishesCrowdingAndThresholds_WhenExtensionIsKnown()
    {
        var result = ScorecardReader.Build(
            "MSFT", Composed(80, 80, 75, extension: 0.10m), FairValuation, Opportunity, VerdictTable, Now,
            business: SoundBusiness, fairValue: CheapFairValue);

        result.Crowding.Class.Should().Be(nameof(CrowdingClass.Normal));
        result.Crowding.NotEvaluableReason.Should().BeNull();
        result.Crowding.ExtendedExtensionThreshold.Should().Be(Opportunity.ExtendedExtensionThreshold);
        result.Crowding.EarlyExtensionThreshold.Should().Be(Opportunity.EarlyExtensionThreshold);
        result.Verdict.Word.Should().Be(nameof(VerdictWord.StrongBuy));
    }

    [Fact]
    public void Build_TimingReadsTheAdjustedStructureScore_AndNeverDecidesTheWord()
    {
        // Raw 75 cut to 20 by the regime haircut reads as a falling trend, and a sound, cheap business is still a STRONG BUY.
        var composed = Composed(raw: 75, adjusted: 20, fundamentals: 80, extension: 0.03m, rationale: ["risk_off_haircut"]);

        var result = ScorecardReader.Build(
            "NVDA", composed, FairValuation, Opportunity, VerdictTable, Now, business: SoundBusiness, fairValue: CheapFairValue);

        result.Structure.RawScore.Should().Be(75);
        result.Structure.AdjustedScore.Should().Be(20);
        result.Timing!.Score.Should().Be(20);
        result.Timing.Note.Should().Be(TimingNotes.Falling);
        result.Verdict.StructureBasis.Should().Be(VerdictDto.AdjustedBasis);
        result.Verdict.Word.Should().Be(nameof(VerdictWord.StrongBuy));
        result.Verdict.FiredRuleId.Should().Be(VerdictRules.StrongBuy);
    }

    [Fact]
    public void Build_AShareThatFellByHalf_IsNotAvoidedOnThePriceDropAlone()
    {
        // The ask behind rules v3: a sound business that fell hard reads on its business and its price tag, not its chart.
        var broken = Composed(raw: 12, adjusted: 12, fundamentals: 80, extension: -0.30m);

        var result = ScorecardReader.Build(
            "FELL", broken, FairValuation, Opportunity, VerdictTable, Now, business: SoundBusiness, fairValue: CheapFairValue);

        result.Verdict.Word.Should().Be(nameof(VerdictWord.StrongBuy));
        result.Timing!.Note.Should().Be(TimingNotes.Falling);
    }

    [Fact]
    public void Build_AShareThatRoseTwofold_IsNotAStrongBuyOnThePriceRiseAlone()
    {
        var risen = Composed(raw: 95, adjusted: 95, fundamentals: 80, extension: 0.08m);

        var result = ScorecardReader.Build(
            "ROSE", risen, FairValuation, Opportunity, VerdictTable, Now, business: SoundBusiness, fairValue: RichFairValue);

        result.Verdict.Word.Should().Be(nameof(VerdictWord.Wait));
        result.Verdict.WaitReason.Should().Be(WaitReasons.Rich);
        result.PriceTag!.Class.Should().Be(nameof(PriceTagClass.Rich));
        result.PriceTag.TurnsBuyBelow.Should().Be(84m);
    }

    [Fact]
    public void Build_SaysTheBasisIsRaw_WhenThereIsNoRegimeReading()
    {
        var composed = Composed(70, 70, 70, 0.03m, rationale: [RegimeScoreAdjuster.NoRegimeData]);

        var result = ScorecardReader.Build("MSFT", composed, FairValuation, Opportunity, VerdictTable, Now);

        result.Verdict.StructureBasis.Should().Be(VerdictDto.RawBasis);
    }

    [Fact]
    public void Build_MarksOnlyTheFirstMatchedRuleAsFired()
    {
        var result = ScorecardReader.Build(
            "MSFT", Composed(80, 75, 75, extension: 0.03m), FairValuation, Opportunity, VerdictTable, Now,
            business: SoundBusiness, fairValue: CheapFairValue);

        result.Verdict.Rules.Should().ContainSingle(r => r.Fired)
            .Which.Id.Should().Be(result.Verdict.FiredRuleId);
        result.Verdict.Rules.Count(r => r.Matched).Should().BeGreaterThan(1);
    }

    [Fact]
    public void Build_NotApplicableValuation_IsNotScored()
    {
        var result = ScorecardReader.Build(
            "BTC", Composed(80, 80, null, 0.03m), ScorecardValuationAxis.NotApplicableAxis, Opportunity, VerdictTable, Now);

        result.Verdict.Word.Should().Be(nameof(VerdictWord.NotScored));
        result.Verdict.FiredRuleId.Should().Be(VerdictRules.OutsideUniverse);
    }

    [Fact]
    public void Scorecard_CarriesNoCompositeNumber()
    {
        var result = ScorecardReader.Build(
            "MSFT", Composed(80, 75, 75, extension: 0.03m), FairValuation, Opportunity, VerdictTable, Now,
            business: SoundBusiness, fairValue: CheapFairValue);

        // SC-003 / 019 FR-007: four axes and a word, never a combined score.
        var json = JsonSerializer.Serialize(result).ToLowerInvariant();
        json.Should().NotContainAny("composite", "overall", "weighted", "totalscore");
    }

    [Fact]
    public async Task ReadAsync_SkipsTheFundamentalsRead_WhenValuationDoesNotApply()
    {
        var fundamentals = new CountingFundamentalsService();
        var reader = Reader(fundamentals);

        var result = await reader.ReadAsync("BTC", ScorecardValuationAxis.NotApplicableAxis, null, CancellationToken.None);

        fundamentals.Calls.Should().Be(0);
        result.Verdict.FiredRuleId.Should().Be(VerdictRules.OutsideUniverse);
    }

    [Fact]
    public async Task ReadAsync_ReusesFactsTheCallerAlreadyRead()
    {
        var fundamentals = new CountingFundamentalsService();
        var reader = Reader(fundamentals);

        await reader.ReadAsync("MSFT", FairValuation, [], CancellationToken.None);
        await reader.ReadAsync("MSFT", FairValuation, null, CancellationToken.None);

        fundamentals.Calls.Should().Be(1);
    }

    [Fact]
    public async Task ReadAsync_WithNoDataAnywhere_IsNotScored()
    {
        var reader = Reader(new CountingFundamentalsService());

        var result = await reader.ReadAsync("ZZZZ", ScorecardValuationAxis.Unavailable, null, CancellationToken.None);

        result.Structure.RawScore.Should().BeNull();
        result.Fundamentals.Score.Should().BeNull();
        result.Crowding.Class.Should().BeNull();
        result.Valuation.NotEvaluableReason.Should().Be(ScorecardValuationAxis.ReasonUnavailable);
        result.Verdict.FiredRuleId.Should().Be(VerdictRules.NoAxisData);
    }

    [Fact]
    public async Task ScorecardQuery_ReadsSectorAndIndustry_FromTheValuationRead()
    {
        var valuation = new Mock<IValuationDataService>();
        valuation.Setup(v => v.GetCurrentMetricsAsync("MSFT", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ValuationCurrentMetrics(
                "MSFT", 100m, 26m, 22m, null, null, 120m, IsStale: false, NotApplicable: false, "Technology", "Software - Infrastructure"));
        var history = new Mock<IValuationHistoryService>();
        history.Setup(h => h.GetTrailingPeHistoryAsync("MSFT", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrailingPeHistory(24m, 5));
        var handler = new GetScorecardQueryHandler(valuation.Object, history.Object, new PeerForwardPeReader(valuation.Object), Reader(new CountingFundamentalsService()));

        var result = await handler.Handle(new GetScorecardQuery(" msft "), CancellationToken.None);

        result.Symbol.Should().Be("MSFT");
        result.Sector.Should().Be("Technology");
        result.Industry.Should().Be("Software - Infrastructure");
    }

    [Fact]
    public async Task ScorecardQuery_HasNoSector_WhenTheValuationIsUnavailableOrNotApplicable()
    {
        var valuation = new Mock<IValuationDataService>();
        valuation.Setup(v => v.GetCurrentMetricsAsync("NOPE", It.IsAny<CancellationToken>())).ReturnsAsync((ValuationCurrentMetrics?)null);
        valuation.Setup(v => v.GetCurrentMetricsAsync("BTC", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ValuationCurrentMetrics("BTC", null, null, null, null, null, null, false, true, null, null));
        var handler = new GetScorecardQueryHandler(valuation.Object, Mock.Of<IValuationHistoryService>(), new PeerForwardPeReader(valuation.Object), Reader(new CountingFundamentalsService()));

        foreach (var symbol in new[] { "NOPE", "BTC" })
        {
            var result = await handler.Handle(new GetScorecardQuery(symbol), CancellationToken.None);
            result.Sector.Should().BeNull();
            result.Industry.Should().BeNull();
        }
    }

    [Fact]
    public void ValuationAxis_ComputesPremiumAndUpside()
    {
        var axis = ScorecardValuationAxis.From(31m, 24m, 5, 28m, 200m, 230m, "USD", false);

        axis.PremiumPct.Should().Be(29.2m);
        axis.ImpliedUpsidePct.Should().Be(15.0m);
        axis.NotEvaluableReason.Should().BeNull();
    }

    [Theory]
    [InlineData(null, 24.0, ScorecardValuationAxis.ReasonNoTrailingPe)]
    [InlineData(-4.0, 24.0, ScorecardValuationAxis.ReasonNoTrailingPe)]
    [InlineData(31.0, null, ScorecardValuationAxis.ReasonNoFiveYearAverage)]
    [InlineData(31.0, 0.0, ScorecardValuationAxis.ReasonNoFiveYearAverage)]
    public void ValuationAxis_NamesWhyThereIsNoPremium(double? trailingPe, double? fiveYearAvg, string reason)
    {
        var axis = ScorecardValuationAxis.From(
            (decimal?)trailingPe, (decimal?)fiveYearAvg, null, null, 100m, null, "USD", false);

        axis.PremiumPct.Should().BeNull();
        axis.ImpliedUpsidePct.Should().BeNull();
        axis.NotEvaluableReason.Should().Be(reason);
    }

    [Fact]
    public void ValuationAxis_FromSnapshot_MapsNullAndNotApplicable()
    {
        ScorecardValuationAxis.From((ValuationSnapshotResult?)null).Should().Be(ScorecardValuationAxis.Unavailable);
        ScorecardValuationAxis.From(ValuationSnapshotResult.ForNonEquity("BTC"))
            .Should().Be(ScorecardValuationAxis.NotApplicableAxis);
    }

    [Fact]
    public void PeerLens_ComparesTheForwardPeWithThePeerMedian_WhenTheOwnHistoryIsMissing()
    {
        var axis = ScorecardValuationAxis.From(26m, null, null, 22m, 100m, 120m, "USD", false);

        var lens = axis.WithPeerLens([20m, 25m, 30m, null, -4m], minPeers: 3);

        lens.PeerForwardPeMedian.Should().Be(25m);
        lens.PeerCount.Should().Be(3);
        lens.PeerPremiumPct.Should().Be(-12.0m);
        lens.PriceLens.Should().Be(PriceLenses.Peers);
        lens.LensPremium().Should().Be(-12.0m);
        lens.PremiumPct.Should().BeNull("the own-history premium stays what it is");
    }

    [Fact]
    public void PeerLens_UsesTheMeanOfTheMiddlePair_ForAnEvenPeerCount()
    {
        var axis = ScorecardValuationAxis.From(null, null, null, 30m, 100m, null, "USD", false);

        axis.WithPeerLens([10m, 20m, 40m, 50m], minPeers: 3).PeerForwardPeMedian.Should().Be(30m);
    }

    [Fact]
    public void PeerLens_RidesBesideTheOwnHistoryAsFacts_AndIsNotWhatTheVerdictReads()
    {
        var withHistory = ScorecardValuationAxis.From(26m, 24m, 5, 22m, 100m, 120m, "USD", false);

        var beside = withHistory.WithPeerLens([20m, 25m, 30m], 3);

        beside.PeerPremiumPct.Should().Be(-12.0m);
        beside.PremiumPct.Should().Be(8.3m);
        beside.PriceLens.Should().Be(PriceLenses.OwnHistory);
        beside.LensPremium().Should().Be(8.3m);
    }

    [Fact]
    public void PeerLens_IsLeftAlone_WhenPeersAreFew_OrTheForwardPeIsMissing()
    {
        var withHistory = ScorecardValuationAxis.From(26m, 24m, 5, 22m, 100m, 120m, "USD", false);
        var noForward = ScorecardValuationAxis.From(26m, null, null, null, 100m, 120m, "USD", false);
        var negativeForward = ScorecardValuationAxis.From(26m, null, null, -3m, 100m, 120m, "USD", false);
        var ok = ScorecardValuationAxis.From(26m, null, null, 22m, 100m, 120m, "USD", false);

        withHistory.WithPeerLens([20m, 25m], 3).Should().Be(withHistory);
        noForward.WithPeerLens([20m, 25m, 30m], 3).Should().Be(noForward);
        negativeForward.WithPeerLens([20m, 25m, 30m], 3).Should().Be(negativeForward);
        ok.WithPeerLens([20m, 25m], 3).Should().Be(ok);
        ok.WithPeerLens([20m, null, -1m, 30m], 3).PriceLens.Should().BeNull("two positive peers are not enough");
        ScorecardValuationAxis.NotApplicableAxis.WithPeerLens([20m, 25m, 30m], 3).Should().Be(ScorecardValuationAxis.NotApplicableAxis);
        withHistory.PriceLens.Should().Be(PriceLenses.OwnHistory);
    }

    [Fact]
    public void Build_ShowsBusinessPriceTagAndTimingSideBySide_AndNoCombinedScore()
    {
        var result = ScorecardReader.Build(
            "MSFT", Composed(80, 80, 75, extension: 0.03m), FairValuation, Opportunity, VerdictTable, Now,
            business: SoundBusiness, fairValue: CheapFairValue);

        result.Business!.Score.Should().BeGreaterThanOrEqualTo(70);
        result.Business.Checks.Select(c => c.Id).Should().Equal("profit", "return", "growth", "strength", "dilution");
        result.PriceTag!.Class.Should().Be(nameof(PriceTagClass.Cheap));
        result.PriceTag.Basis.Should().Be(PriceTagBases.DcfAndPeers);
        result.PriceTag.FairLow.Should().Be(140m);
        result.PriceTag.FairHigh.Should().Be(170m);
        result.Timing!.Note.Should().Be(TimingNotes.Steady);
        result.Verdict.PriceLens.Should().Be(PriceTagBases.DcfAndPeers);
    }

    [Fact]
    public void Build_WithoutFilingsOrFairValue_ReadsWaitNamingWhatIsUnread()
    {
        var noBusiness = ScorecardReader.Build(
            "NEW", Composed(80, 80, 75, extension: 0.03m), FairValuation, Opportunity, VerdictTable, Now, fairValue: CheapFairValue);
        var noPriceTag = ScorecardReader.Build(
            "NEW", Composed(80, 80, 75, extension: 0.03m), ScorecardValuationAxis.Unavailable, Opportunity, VerdictTable, Now,
            business: SoundBusiness);

        noBusiness.Verdict.FiredRuleId.Should().Be(VerdictRules.BusinessUnread);
        noBusiness.Verdict.WaitReason.Should().Be(WaitReasons.BusinessUnread);
        noPriceTag.Verdict.FiredRuleId.Should().Be(VerdictRules.PriceUnread);
        noPriceTag.Verdict.WaitReasonLabel.Should().Be("Price tag not read");
    }

    [Fact]
    public void Build_AStalePrice_DecidesNothing_SoTheWordCannotRiseAboveWait()
    {
        var stale = ScorecardValuationAxis.From(26m, 24m, 5, 22m, 100m, 120m, "USD", true);

        var result = ScorecardReader.Build(
            "OLD", Composed(80, 80, 75, extension: 0.03m), stale, Opportunity, VerdictTable, Now,
            business: SoundBusiness, fairValue: CheapFairValue);

        result.PriceTag!.Class.Should().Be(nameof(PriceTagClass.Unread));
        result.Verdict.Word.Should().Be(nameof(VerdictWord.Wait));
        result.Verdict.FiredRuleId.Should().Be(VerdictRules.PriceUnread);
    }

    [Fact]
    public void Build_StaleBars_MakeTheTimingNoteUnread_ButChangeNoWord()
    {
        var fresh = ScorecardReader.Build(
            "MSFT", Composed(80, 80, 75, extension: 0.03m), FairValuation, Opportunity, VerdictTable, Now,
            business: SoundBusiness, fairValue: CheapFairValue);
        var stale = ScorecardReader.Build(
            "MSFT", Composed(80, 80, 75, extension: 0.03m), FairValuation, Opportunity, VerdictTable, Now,
            business: SoundBusiness, fairValue: CheapFairValue, structureStale: true);

        stale.Timing!.Note.Should().Be(TimingNotes.Unread);
        stale.Verdict.Word.Should().Be(fresh.Verdict.Word);
    }

    [Fact]
    public void Build_NamesTheReasonOfAWait_OnTheVerdict()
    {
        var result = ScorecardReader.Build(
            "MSFT", Composed(45, 45, 85, extension: 0.03m), FairValuation, Opportunity, VerdictTable, Now,
            business: SoundBusiness, fairValue: RichFairValue);

        result.Verdict.Word.Should().Be(nameof(VerdictWord.Wait));
        result.Verdict.FiredRuleId.Should().Be(VerdictRules.Rich);
        result.Verdict.WaitReason.Should().Be(WaitReasons.Rich);
        result.Verdict.WaitReasonLabel.Should().Be("Price is rich");
        ScorecardReader.Build(
                "MSFT", Composed(80, 80, 75, extension: 0.03m), FairValuation, Opportunity, VerdictTable, Now,
                business: SoundBusiness, fairValue: CheapFairValue)
            .Verdict.WaitReasonLabel.Should().BeNull();
    }

    [Fact]
    public async Task ScorecardQuery_FallsBackToThePeerForwardPe_OnlyWhenTheFiveYearHistoryIsMissing()
    {
        var valuation = new Mock<IValuationDataService>();
        valuation.Setup(v => v.GetCurrentMetricsAsync("NEW", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Metrics("NEW", forwardPe: 20m));
        valuation.Setup(v => v.GetPeerSymbolsAsync("NEW", It.IsAny<CancellationToken>()))
            .ReturnsAsync(["P1", "P2", "P3", "NEW"]);
        foreach (var (symbol, pe) in new[] { ("P1", 24m), ("P2", 25m), ("P3", 26m) })
        {
            valuation.Setup(v => v.GetCurrentMetricsAsync(symbol, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Metrics(symbol, forwardPe: pe));
        }

        var history = new Mock<IValuationHistoryService>();
        history.Setup(h => h.GetTrailingPeHistoryAsync("NEW", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrailingPeHistory(null, null));
        var handler = new GetScorecardQueryHandler(
            valuation.Object, history.Object, new PeerForwardPeReader(valuation.Object), Reader(new CountingFundamentalsService()));

        var result = await handler.Handle(new GetScorecardQuery("new"), CancellationToken.None);

        result.Valuation.PremiumPct.Should().BeNull();
        result.Valuation.PeerPremiumPct.Should().Be(-20.0m);
        result.Valuation.PeerCount.Should().Be(3);
        result.Valuation.PriceLens.Should().Be(PriceLenses.Peers);
        result.Verdict.PriceLens.Should().BeNull("the peer forward P/E is shown beside the verdict but no rule reads it");
        valuation.Verify(v => v.GetCurrentMetricsAsync("NEW", It.IsAny<CancellationToken>()), Times.Once);

        // With a five-year history the peers are never asked for.
        history.Setup(h => h.GetTrailingPeHistoryAsync("NEW", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrailingPeHistory(24m, 5));
        valuation.Invocations.Clear();
        var own = await handler.Handle(new GetScorecardQuery("NEW"), CancellationToken.None);

        own.Valuation.PriceLens.Should().Be(PriceLenses.OwnHistory);
        own.Valuation.PeerPremiumPct.Should().BeNull();
        valuation.Verify(v => v.GetPeerSymbolsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ReadAsync_LeavesTheBankChecksOut_WhenTheIndustryIsABank()
    {
        var business = new Mock<IBusinessInputsReader>();
        business.Setup(b => b.ReadAsync("JPM", It.IsAny<CancellationToken>())).ReturnsAsync(SoundBusiness.Years);
        var fair = new Mock<IFairValueReader>();
        fair.Setup(f => f.ReadAsync("JPM", It.IsAny<CancellationToken>())).ReturnsAsync(FairFairValue);
        var reader = Reader(new CountingFundamentalsService(), business.Object, fair.Object);

        var result = await reader.ReadAsync("JPM", FairValuation, [], CancellationToken.None, industry: "Banks - Diversified");

        result.Business!.Checks.Single(c => c.Id == BusinessCheckIds.Profit).State.Should().Be(nameof(BusinessCheckState.LeftOut));
        result.Business.Checks.Single(c => c.Id == BusinessCheckIds.Strength).State.Should().Be(nameof(BusinessCheckState.LeftOut));
    }

    [Fact]
    public async Task ReadAsync_ReadsTheBusinessChecks_WhenTheIndustryIsNotAFinancial()
    {
        var business = new Mock<IBusinessInputsReader>();
        business.Setup(b => b.ReadAsync("MSFT", It.IsAny<CancellationToken>())).ReturnsAsync(SoundBusiness.Years);
        var reader = Reader(new CountingFundamentalsService(), business.Object, null);

        var result = await reader.ReadAsync("MSFT", FairValuation, [], CancellationToken.None, industry: "Software - Infrastructure");

        result.Business!.Checks.Single(c => c.Id == BusinessCheckIds.Profit).State.Should().Be(nameof(BusinessCheckState.Scored));
    }

    [Fact]
    public async Task ReadAsync_LeavesBusinessUnreadButStillReadsFairValue_WhenTheBusinessFiguresFail()
    {
        var business = new Mock<IBusinessInputsReader>();
        business.Setup(b => b.ReadAsync("MSFT", It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("filings down"));
        var fair = new Mock<IFairValueReader>();
        fair.Setup(f => f.ReadAsync("MSFT", It.IsAny<CancellationToken>())).ReturnsAsync(FairFairValue);
        var reader = Reader(new CountingFundamentalsService(), business.Object, fair.Object);

        var result = await reader.ReadAsync("MSFT", FairValuation, [], CancellationToken.None);

        result.Business!.Score.Should().BeNull();
        result.PriceTag!.Class.Should().Be("Fair");
        fair.Verify(f => f.ReadAsync("MSFT", It.IsAny<CancellationToken>()), Times.Once);
    }

    private static ValuationCurrentMetrics Metrics(string ticker, decimal forwardPe) =>
        new(ticker, 100m, 26m, forwardPe, null, null, 120m, IsStale: false, NotApplicable: false, "Technology", "Software");

    private static ScorecardReader Reader(
        IFundamentalsService fundamentals, IBusinessInputsReader? business = null, IFairValueReader? fairValue = null) =>
        new(
            new FakeMarketStructureReader(),
            fundamentals,
            new FakeMarketRegimeSource(),
            Options.Create(Opportunity),
            Options.Create(VerdictTable),
            businessReader: business,
            fairValueReader: fairValue);

    private static ComposedScorecard Composed(
        int? raw, int? adjusted, int? fundamentals, decimal? extension, IReadOnlyList<string>? rationale = null)
    {
        var evidence = ScoreEvidence.Empty with { ExtensionFromMa50 = extension, VolumeRatio = extension is null ? null : 1.0m, RevenueYoy = 0.15m };
        var crowding = CrowdingClassifier.Classify(extension, evidence.VolumeRatio, Opportunity);
        var regime = new RegimeAdjustment(
            raw, adjusted, (adjusted ?? 0) - (raw ?? 0), rationale ?? ["risk_on"], "Normal", "Normal", false, 15m, 1m, Now);
        return new ComposedScorecard(raw, fundamentals, crowding, evidence, regime);
    }

    private sealed class CountingFundamentalsService : IFundamentalsService
    {
        public int Calls { get; private set; }

        public Task<FundamentalsResult> GetFundamentalsAsync(string ticker, int maxPerConcept, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(FakeFundamentalsService.ResultFor(ticker, []));
        }
    }
}
