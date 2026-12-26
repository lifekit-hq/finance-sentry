namespace FinanceSentry.Modules.Research.Tests.Scorecards;

using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FluentAssertions;
using Xunit;

/// <summary>
/// The price tag of verdict rules v3 (FIS-77 plan, "How the new word is decided"): the price against a fair-value range
/// from the DCF and the peer comparison. Cheap at or below 0.8 times the low end, Rich at or above 1.2 times the high end,
/// Fair between, unread when the models cannot be read or disagree by more than twice; the own-history premium reads only when neither model does.
/// </summary>
public sealed class PriceTagScorerTests
{
    private static readonly VerdictOptions Options = new();

    // DCF range 140 to 170 and a peer value of 150 give a fair range of 140 to 170: Cheap at or below 112, Rich at or above 204.
    [Theory]
    [InlineData(100, PriceTagClass.Cheap)]
    [InlineData(112, PriceTagClass.Cheap)]
    [InlineData(112.01, PriceTagClass.Fair)]
    [InlineData(150, PriceTagClass.Fair)]
    [InlineData(203.99, PriceTagClass.Fair)]
    [InlineData(204, PriceTagClass.Rich)]
    [InlineData(260, PriceTagClass.Rich)]
    public void BothModels_TheRangeIsTheLowerLowAndTheHigherHigh(double price, PriceTagClass expected)
    {
        var tag = PriceTagScorer.Read(Inputs((decimal)price, dcf: (140m, 170m), peer: 150m), Options);

        tag.Class.Should().Be(expected);
        tag.Basis.Should().Be(PriceTagBases.DcfAndPeers);
        tag.FairLow.Should().Be(140m);
        tag.FairHigh.Should().Be(170m);
    }

    [Fact]
    public void ThePeerValueOutsideTheDcfRange_WidensTheRangeBothWays()
    {
        PriceTagScorer.Read(Inputs(100m, dcf: (140m, 170m), peer: 120m), Options).FairLow.Should().Be(120m);
        PriceTagScorer.Read(Inputs(100m, dcf: (140m, 170m), peer: 190m), Options).FairHigh.Should().Be(190m);
    }

    [Fact]
    public void ARichShare_NamesThePriceAtWhichItStopsBeingRich()
    {
        var tag = PriceTagScorer.Read(Inputs(260m, dcf: (140m, 170m), peer: 150m), Options);

        tag.TurnsBuyBelow.Should().Be(204m);
        tag.Reason.Should().Be("price 260 against fair value 140 to 170 from the DCF and the peer comparison");
    }

    [Fact]
    public void ACheapOrFairShare_HasNoTurnsBuyPrice()
    {
        PriceTagScorer.Read(Inputs(100m, dcf: (140m, 170m), peer: 150m), Options).TurnsBuyBelow.Should().BeNull();
        PriceTagScorer.Read(Inputs(150m, dcf: (140m, 170m), peer: 150m), Options).TurnsBuyBelow.Should().BeNull();
    }

    [Fact]
    public void ASingleModel_UsesItsOwnRange_AndTheReasonSaysSo()
    {
        var dcfOnly = PriceTagScorer.Read(Inputs(70m, dcf: (90m, 120m), peer: null), Options);
        var peersOnly = PriceTagScorer.Read(Inputs(80m, dcf: null, peer: 100m), Options);

        dcfOnly.Class.Should().Be(PriceTagClass.Cheap);
        dcfOnly.Basis.Should().Be(PriceTagBases.DcfOnly);
        dcfOnly.Reason.Should().Contain("the DCF alone (the peer comparison could not be read)");
        peersOnly.Class.Should().Be(PriceTagClass.Cheap);
        peersOnly.Basis.Should().Be(PriceTagBases.PeersOnly);
        peersOnly.Reason.Should().Contain("the peer comparison alone (the DCF could not be read)");
        PriceTagScorer.Read(Inputs(121m, dcf: null, peer: 100m), Options).Class.Should().Be(PriceTagClass.Rich);
    }

    [Theory]
    [InlineData(25.0)]
    [InlineData(0.0)]
    [InlineData(-25.0)]
    public void ModelsThatDisagreeWidely_AreUnread_WhateverTheOwnHistoryPremiumSays(double premium)
    {
        // The approved plan: disagreeing models read unread and WAIT. DCF 50 to 60 and peers 130: the high end
        // is 2.6 times the low end, above the limit of 2, and the own-history P/E is not read in their place.
        var tag = PriceTagScorer.Read(Inputs(100m, dcf: (50m, 60m), peer: 130m, premium: (decimal)premium), Options);

        tag.Class.Should().Be(PriceTagClass.Unread);
        tag.Basis.Should().Be(PriceTagBases.None);
        tag.Reason.Should().Contain("the DCF and the peer comparison disagree widely (50 to 130)");
    }

    [Fact]
    public void ModelsThatDisagreeExactlyTwofold_AreStillRead()
    {
        PriceTagScorer.Read(Inputs(100m, dcf: (60m, 70m), peer: 120m), Options).Basis.Should().Be(PriceTagBases.DcfAndPeers);
    }

    [Fact]
    public void NoModel_FallsBackToTheOwnHistoryPremium_AndIsUnreadWithoutIt()
    {
        PriceTagScorer.Read(Inputs(100m, dcf: null, peer: null, premium: 5m), Options).Class.Should().Be(PriceTagClass.Fair);
        var unread = PriceTagScorer.Read(Inputs(100m, dcf: null, peer: null), Options);

        unread.Class.Should().Be(PriceTagClass.Unread);
        unread.Reason.Should().Contain("neither the DCF nor the peer comparison could be read");
    }

    [Fact]
    public void ARichOwnHistoryReading_NamesThePriceAtWhichThePremiumFallsToTheRichLine()
    {
        // Premium +50% at a price of 120: the Rich line is +20%, so the price at that line is 120 x 1.2 / 1.5 = 96.
        var tag = PriceTagScorer.Read(Inputs(120m, dcf: null, peer: null, premium: 50m), Options);

        tag.Class.Should().Be(PriceTagClass.Rich);
        tag.TurnsBuyBelow.Should().Be(96m);
    }

    [Fact]
    public void AStalePrice_DecidesNothing_EvenWithBothModels()
    {
        var tag = PriceTagScorer.Read(Inputs(100m, dcf: (140m, 170m), peer: 150m) with { PriceStale = true }, Options);

        tag.Class.Should().Be(PriceTagClass.Unread);
        tag.Reason.Should().Contain("stale");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0.0)]
    public void NoPrice_IsUnread(double? price)
    {
        PriceTagScorer.Read(Inputs((decimal?)price, dcf: (140m, 170m), peer: 150m), Options).Class.Should().Be(PriceTagClass.Unread);
    }

    [Fact]
    public void AModelInAnotherCurrency_IsIgnored_NeverCompared()
    {
        var inputs = Inputs(100m, dcf: (140m, 170m), peer: 150m) with { DcfCurrency = "EUR" };

        var tag = PriceTagScorer.Read(inputs, Options);

        tag.Basis.Should().Be(PriceTagBases.PeersOnly);
        tag.DcfLow.Should().BeNull();
    }

    [Fact]
    public void TheBarsComeFromOptions()
    {
        var strict = new VerdictOptions { CheapAtOrBelowFairLowShare = 0.5m };

        PriceTagScorer.Read(Inputs(100m, dcf: (140m, 170m), peer: 150m), strict).Class.Should().Be(PriceTagClass.Fair);
    }

    // FIS-100 reason fix: the read says why a model gave no figure, and changes no class and no figure.
    [Fact]
    public void ADcfWithNoOperatingProfit_NamesItsReason_WhereTheTagIsUnread()
    {
        var inputs = Inputs(100m, dcf: null, peer: null) with
        {
            DcfReason = "NO_OPERATING_PROFIT",
            DcfDetail = "the latest annual operating income or the 3-year average margin is not positive",
            PeerReason = "INSUFFICIENT_PEERS",
        };

        var tag = PriceTagScorer.Read(inputs, Options);

        tag.Class.Should().Be(PriceTagClass.Unread);
        tag.Reason.Should().Be(
            "neither the DCF nor the peer comparison could be read: the DCF: no operating profit "
            + "(the latest annual operating income or the 3-year average margin is not positive): "
            + "the peer comparison: insufficient peers, and the P/E has no five-year average to read against");
        (tag.DcfReason, tag.PeerReason).Should().Be(("NO_OPERATING_PROFIT", "INSUFFICIENT_PEERS"));
    }

    [Fact]
    public void ASingleModel_SaysWhyTheOtherWasMissing_WithoutChangingTheClass()
    {
        var withReason = Inputs(70m, dcf: (90m, 120m), peer: null) with { PeerReason = "INSUFFICIENT_PEERS" };
        var without = Inputs(70m, dcf: (90m, 120m), peer: null);

        var tag = PriceTagScorer.Read(withReason, Options);
        var plain = PriceTagScorer.Read(without, Options);

        tag.Reason.Should().Contain("the DCF alone (the peer comparison could not be read: insufficient peers)");
        (tag.Class, tag.FairLow, tag.FairHigh, tag.TurnsBuyBelow)
            .Should().Be((plain.Class, plain.FairLow, plain.FairHigh, plain.TurnsBuyBelow));
    }

    private static PriceTagInputs Inputs(
        decimal? price, (decimal Low, decimal High)? dcf, decimal? peer, decimal? premium = null) =>
        new(price, false, "USD", dcf?.Low, dcf?.High, dcf is null ? null : "USD", peer, peer is null ? null : "USD", premium);
}
