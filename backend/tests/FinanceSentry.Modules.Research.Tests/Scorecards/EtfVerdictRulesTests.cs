namespace FinanceSentry.Modules.Research.Tests.Scorecards;

using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FluentAssertions;
using Xunit;

/// <summary>
/// The published ETF table, version 2, as a fixture: a fund is read through its top-ten holdings and its own trend is a
/// timing note that decides nothing (FIS-77 plan). Each row is a look-through and the rule it must fire, so a threshold or
/// order change that moves a word fails here and has to bump <see cref="VerdictOptions.EtfRulesVersion"/>.
/// </summary>
public sealed class EtfVerdictRulesTests
{
    private static readonly VerdictOptions Options = new();

    // name, fund timing score, buy share %, avoid share %, rule, word
    public static TheoryData<string, int?, double?, double?, string, VerdictWord> Calibration => new()
    {
        { "nothing read", null, null, null, EtfVerdictRules.NoData, VerdictWord.NotScored },
        { "most of the weight reads AVOID", 80, 10.0, 60.0, EtfVerdictRules.Avoid, VerdictWord.Avoid },
        { "most reads AVOID, fund chart broken", 5, 0.0, 51.0, EtfVerdictRules.Avoid, VerdictWord.Avoid },
        { "most reads BUY", 60, 70.0, 10.0, EtfVerdictRules.Buy, VerdictWord.Buy },
        { "most reads BUY, fund chart falling", 10, 50.1, 0.0, EtfVerdictRules.Buy, VerdictWord.Buy },
        { "capped at BUY", 99, 100.0, 0.0, EtfVerdictRules.Buy, VerdictWord.Buy },
        { "half the weight is not most", 70, 50.0, 20.0, EtfVerdictRules.Otherwise, VerdictWord.Wait },
        { "half avoid is not most", 70, 20.0, 50.0, EtfVerdictRules.Otherwise, VerdictWord.Wait },
        { "holdings read, trend unread", null, 30.0, 30.0, EtfVerdictRules.Otherwise, VerdictWord.Wait },
        { "holdings missing, trend read", 80, null, null, EtfVerdictRules.Otherwise, VerdictWord.Wait },
    };

    [Theory]
    [MemberData(nameof(Calibration))]
    public void Calibration_FiresTheExpectedRule(
        string name, int? timing, double? buyShare, double? avoidShare, string expectedRule, VerdictWord expectedWord)
    {
        var verdict = EtfVerdictRules.Evaluate(Inputs(timing, buyShare, avoidShare), Options);

        verdict.FiredRuleId.Should().Be(expectedRule, name);
        verdict.Word.Should().Be(expectedWord, name);
        verdict.RulesVersion.Should().Be(Options.EtfRulesVersion);
        EtfVerdictRules.Reads(verdict).Should().BeTrue();
    }

    [Fact]
    public void EveryRuleOfTheTable_FiresForAtLeastOneCalibrationRow()
    {
        var fired = Calibration.Select(row => (string)row[4]).ToHashSet();

        var all = EtfVerdictRules.Evaluate(Inputs(null, null, null), Options).Rules.Select(r => r.Id);
        fired.Should().BeEquivalentTo(all);
    }

    [Fact]
    public void Evaluate_ReturnsTheWholeTableInOrder()
    {
        var verdict = EtfVerdictRules.Evaluate(Inputs(60, 70.0, 10.0), Options);

        verdict.Rules.Select(r => r.Id).Should().Equal(
            EtfVerdictRules.NoData,
            EtfVerdictRules.Avoid,
            EtfVerdictRules.Buy,
            EtfVerdictRules.Otherwise);
    }

    [Fact]
    public void NoRuleOfTheTable_ReadsStrongBuy()
    {
        var verdict = EtfVerdictRules.Evaluate(Inputs(100, 100.0, 0.0), Options);

        verdict.Rules.Select(r => r.Word).Should().NotContain(VerdictWord.StrongBuy);
    }

    [Fact]
    public void TheFundsOwnTrend_NeverDecidesTheWord()
    {
        foreach (var timing in new int?[] { null, 0, 29, 30, 100 })
        {
            EtfVerdictRules.Evaluate(Inputs(timing, 70.0, 0.0), Options).Word.Should().Be(VerdictWord.Buy, $"timing {timing}");
        }
    }

    [Fact]
    public void MissingLookThrough_IsPublishedAsNullActual_AndNeverMeetsTheBuyBar()
    {
        var verdict = EtfVerdictRules.Evaluate(Inputs(80, null, null), Options);

        var buy = verdict.Rules.Single(r => r.Id == EtfVerdictRules.Buy);
        buy.Matched.Should().BeFalse();
        var lookThrough = buy.Conditions.Single(c => c.Axis == VerdictAxis.LookThrough);
        lookThrough.Actual.Should().BeNull();
        lookThrough.Met.Should().BeFalse();
        verdict.Rules.Single(r => r.Id == EtfVerdictRules.Otherwise).Description
            .Should().Contain("top holdings could not be read, so the look-through was not applied");
    }

    [Fact]
    public void Otherwise_NamesTheSharesWithTheirValues()
    {
        var verdict = EtfVerdictRules.Evaluate(Inputs(45, 40.0, 25.0), Options);

        verdict.Rules.Single(r => r.Id == EtfVerdictRules.Otherwise).Description.Should().Contain(
            "40% of its top-10 weight reads BUY or better and 25% reads AVOID (more than 50% of either is needed)");
    }

    // DRAM as Yahoo listed it: three holdings, 9.57% of them a money-market line. The table names the weight its shares
    // stand on, so a share over three lines outside cash never reads as one over the top 10.
    [Fact]
    public void AShortListWithCash_IsTheWeightEveryLookThroughRuleNames()
    {
        var inputs = Inputs(17, 0.0, 0.0) with { LookThrough = new LookThroughReading(3, 9.57m) };

        var descriptions = EtfVerdictRules.Evaluate(inputs, Options).Rules.ToDictionary(r => r.Id, r => r.Description);

        descriptions[EtfVerdictRules.Avoid].Should().Be("More than 50% of the fund's listed weight outside cash reads AVOID.");
        descriptions[EtfVerdictRules.Buy].Should().Be("More than 50% of the fund's listed weight outside cash reads BUY or STRONG BUY.");
        descriptions[EtfVerdictRules.Otherwise].Should().Contain("0% of its listed weight outside cash reads BUY or better");
    }

    // Both shares sit on the look-through axis, so the condition's subject is all that tells the AVOID condition from the
    // BUY one in the rule table, and it names the weight each share is taken over as the rule's description does.
    [Fact]
    public void EachLookThroughCondition_NamesTheShareItMeasures_AndTheWeightItIsTakenOver()
    {
        var topTen = Inputs(60, 70.0, 10.0) with { LookThrough = new LookThroughReading(10, 0m) };
        var dram = Inputs(17, 0.0, 0.0) with { LookThrough = new LookThroughReading(3, 9.57m) };

        Subjects(topTen).Should().Equal(
            "Share of the top-10 weight reading AVOID", "Share of the top-10 weight reading BUY or better");
        Subjects(dram).Should().Equal(
            "Share of the listed weight outside cash reading AVOID", "Share of the listed weight outside cash reading BUY or better");
    }

    [Fact]
    public void Evaluate_ReadsTheThresholdsFromTheOptions()
    {
        var strict = new VerdictOptions { EtfBuyWeightSharePctAbove = 80m };

        EtfVerdictRules.Evaluate(Inputs(75, 79.0, 0.0), strict).Word.Should().Be(VerdictWord.Wait);
        EtfVerdictRules.Evaluate(Inputs(75, 81.0, 0.0), strict).Word.Should().Be(VerdictWord.Buy);
        EtfVerdictRules.Evaluate(Inputs(75, 0.0, 81.0), strict).Word.Should().Be(VerdictWord.Avoid);
    }

    [Fact]
    public void ASingleNameVerdict_IsNotReadAsAnEtfVerdict()
    {
        var verdict = VerdictRules.Evaluate(
            new VerdictInputs(
                false,
                new BusinessReading(78, [], 3, null, null),
                new PriceTagReading(PriceTagClass.Cheap, PriceTagBases.DcfAndPeers, 100m, null, null, null, null, null, null, null, "USD", "cheap"),
                new TimingReading(60, "Normal", TimingNotes.Steady, "steady")),
            Options);

        EtfVerdictRules.Reads(verdict).Should().BeFalse();
    }

    private static IEnumerable<string?> Subjects(EtfVerdictInputs inputs) =>
        EtfVerdictRules.Evaluate(inputs, Options).Rules
            .Where(r => r.Id is EtfVerdictRules.Avoid or EtfVerdictRules.Buy)
            .Select(r => r.Conditions.Single().Subject);

    private static EtfVerdictInputs Inputs(int? timing, double? buyShare, double? avoidShare) =>
        new(
            (decimal?)buyShare,
            (decimal?)avoidShare,
            timing is null
                ? new TimingReading(null, null, TimingNotes.Unread, "no structure score")
                : new TimingReading(timing, "Normal", timing < 30 ? TimingNotes.Falling : TimingNotes.Steady, "structure"));
}

public sealed class LookThroughWeightsTests
{
    [Fact]
    public void Share_IsTheBuyOrBetterWeightOverTheWholeListedWeight()
    {
        WeightedWord[] holdings =
        [
            new(40m, VerdictWord.Buy),
            new(20m, VerdictWord.StrongBuy),
            new(30m, VerdictWord.Wait),
            new(10m, VerdictWord.Avoid),
        ];

        LookThroughWeights.Covered(holdings).Should().Be(100m);
        LookThroughWeights.BuyWeight(holdings).Should().Be(60m);
        LookThroughWeights.BuyWeightSharePct(holdings).Should().Be(60m);
    }

    [Fact]
    public void AHoldingThatCouldNotBeScored_CountsAgainstTheFund()
    {
        WeightedWord[] holdings = [new(30m, VerdictWord.Buy), new(30m, null), new(40m, VerdictWord.NotScored)];

        LookThroughWeights.BuyWeightSharePct(holdings).Should().Be(30m);
    }

    [Fact]
    public void Share_IsRoundedToOneDecimal()
    {
        WeightedWord[] holdings = [new(1m, VerdictWord.Buy), new(2m, VerdictWord.Wait)];

        LookThroughWeights.BuyWeightSharePct(holdings).Should().Be(33.3m);
    }

    [Fact]
    public void NoHoldings_HaveNoShare()
    {
        LookThroughWeights.BuyWeightSharePct([]).Should().BeNull();
    }

    [Fact]
    public void ACashLine_IsLeftOutOfBothShares()
    {
        // The Roundhill Memory ETF's listed weights (Yahoo topHoldings, 2026-12-31): two equities and a money-market line.
        WeightedWord[] holdings =
        [
            new(18.21m, VerdictWord.Buy),
            new(15.46m, VerdictWord.Avoid),
            new(9.57m, null, Cash: true),
        ];

        LookThroughWeights.Covered(holdings).Should().Be(43.24m);
        LookThroughWeights.CashWeight(holdings).Should().Be(9.57m);
        LookThroughWeights.BuyWeightSharePct(holdings).Should().Be(54.1m);
        LookThroughWeights.AvoidWeightSharePct(holdings).Should().Be(45.9m);
    }

    [Fact]
    public void OnlyCashListed_HasNoShare()
    {
        LookThroughWeights.BuyWeightSharePct([new(9.57m, null, Cash: true)]).Should().BeNull();
    }

    [Fact]
    public void AvoidShare_IsTheAvoidWeightOverTheWholeListedWeight()
    {
        WeightedWord[] holdings = [new(40m, VerdictWord.Avoid), new(20m, VerdictWord.Wait), new(40m, VerdictWord.Buy)];

        LookThroughWeights.AvoidWeight(holdings).Should().Be(40m);
        LookThroughWeights.AvoidWeightSharePct(holdings).Should().Be(40m);
    }
}
