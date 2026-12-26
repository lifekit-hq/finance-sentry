namespace FinanceSentry.Modules.Research.Tests.Scorecards;

using System.Globalization;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FluentAssertions;
using Xunit;

/// <summary>
/// Verdict rules v3 as a fixture. The word comes from Business and the price tag; the trend is a timing note that never
/// decides it (FIS-77 plan, "How the new word is decided"). Each row is a pair of readings and the rule it must fire, so a
/// threshold or order change that moves a word fails here and has to bump <see cref="VerdictOptions.RulesVersion"/>.
/// </summary>
public sealed class VerdictRulesTests
{
    private static readonly VerdictOptions Options = new();

    // name, business score, price tag, timing score, rule, word
    public static TheoryData<string, int?, PriceTagClass, int?, string, VerdictWord> Calibration => new()
    {
        { "nothing read", null, PriceTagClass.Unread, null, VerdictRules.NoAxisData, VerdictWord.NotScored },
        { "weak business, cheap price", 29, PriceTagClass.Cheap, 80, VerdictRules.WeakBusiness, VerdictWord.Avoid },
        { "weak business, rich price", 10, PriceTagClass.Rich, 80, VerdictRules.WeakBusiness, VerdictWord.Avoid },
        { "business unread, price cheap", null, PriceTagClass.Cheap, 80, VerdictRules.BusinessUnread, VerdictWord.Wait },
        { "business unread, price unread, trend read", null, PriceTagClass.Unread, 60, VerdictRules.BusinessUnread, VerdictWord.Wait },
        { "business 30 is middling", 30, PriceTagClass.Cheap, 80, VerdictRules.BusinessMiddling, VerdictWord.Wait },
        { "business 49 is middling", 49, PriceTagClass.Cheap, 80, VerdictRules.BusinessMiddling, VerdictWord.Wait },
        { "sound business, price unread", 75, PriceTagClass.Unread, 80, VerdictRules.PriceUnread, VerdictWord.Wait },
        { "sound business, rich", 85, PriceTagClass.Rich, 80, VerdictRules.Rich, VerdictWord.Wait },
        { "strong business, cheap", 70, PriceTagClass.Cheap, 80, VerdictRules.StrongBuy, VerdictWord.StrongBuy },
        { "strong business, cheap, falling trend", 90, PriceTagClass.Cheap, 10, VerdictRules.StrongBuy, VerdictWord.StrongBuy },
        { "strong business, cheap, trend unread", 90, PriceTagClass.Cheap, null, VerdictRules.StrongBuy, VerdictWord.StrongBuy },
        { "business 69, cheap", 69, PriceTagClass.Cheap, 80, VerdictRules.Buy, VerdictWord.Buy },
        { "business 50, cheap", 50, PriceTagClass.Cheap, 80, VerdictRules.Buy, VerdictWord.Buy },
        { "strong business, fair", 90, PriceTagClass.Fair, 80, VerdictRules.Buy, VerdictWord.Buy },
        { "business 50, fair, falling trend", 50, PriceTagClass.Fair, 5, VerdictRules.Buy, VerdictWord.Buy },
    };

    [Theory]
    [MemberData(nameof(Calibration))]
    public void Calibration_FiresTheExpectedRule(
        string name, int? business, PriceTagClass priceTag, int? timing, string expectedRule, VerdictWord expectedWord)
    {
        var verdict = VerdictRules.Evaluate(Inputs(business, priceTag, timing), Options);

        verdict.FiredRuleId.Should().Be(expectedRule, name);
        verdict.Word.Should().Be(expectedWord, name);
        verdict.RulesVersion.Should().Be(Options.RulesVersion);
    }

    [Theory]
    [MemberData(nameof(Calibration))]
    public void Calibration_WordIsReDerivableFromThePublishedConditions(
        string name, int? business, PriceTagClass priceTag, int? timing, string expectedRule, VerdictWord expectedWord)
    {
        _ = expectedRule;
        _ = expectedWord;
        var verdict = VerdictRules.Evaluate(Inputs(business, priceTag, timing), Options);

        var reDerived = verdict.Rules.First(r => r.Conditions.All(ReCheck));
        reDerived.Id.Should().Be(verdict.FiredRuleId, name);
        reDerived.Word.Should().Be(verdict.Word, name);
        verdict.Rules.Should().OnlyContain(r => r.Matched == r.Conditions.All(ReCheck), name);
    }

    [Fact]
    public void ASoundBusinessInAFallingTrend_IsNotAvoided_AndTheTimingNeverDecides()
    {
        // The captain's ask: a share that fell by half must not read AVOID on the price drop alone.
        foreach (var timing in new int?[] { null, 0, 10, 29, 30, 60, 100 })
        {
            var word = VerdictRules.Evaluate(Inputs(78, PriceTagClass.Cheap, timing), Options).Word;
            word.Should().Be(VerdictWord.StrongBuy, $"timing {timing}");
        }
    }

    [Fact]
    public void EveryRuleOfTheTable_FiresForAtLeastOneCalibrationRow()
    {
        var fired = Calibration.Select(row => (string)row[4]).ToHashSet();

        var all = VerdictRules.Evaluate(Inputs(null, PriceTagClass.Unread, null), Options).Rules.Select(r => r.Id);
        fired.Add(VerdictRules.OutsideUniverse);
        fired.Add(VerdictRules.Otherwise);
        fired.Should().BeEquivalentTo(all);
    }

    [Fact]
    public void Evaluate_ReturnsTheWholeTableInOrder()
    {
        var verdict = VerdictRules.Evaluate(Inputs(78, PriceTagClass.Cheap, 60), Options);

        verdict.Rules.Select(r => r.Id).Should().Equal(
            VerdictRules.OutsideUniverse,
            VerdictRules.NoAxisData,
            VerdictRules.WeakBusiness,
            VerdictRules.BusinessUnread,
            VerdictRules.BusinessMiddling,
            VerdictRules.PriceUnread,
            VerdictRules.Rich,
            VerdictRules.StrongBuy,
            VerdictRules.Buy,
            VerdictRules.Otherwise);
        verdict.Rules.Single(r => r.Id == VerdictRules.Otherwise).Conditions.Should().BeEmpty();
    }

    [Fact]
    public void OutsideTheUniverse_IsNotScored_WhateverTheReadings()
    {
        var verdict = VerdictRules.Evaluate(Inputs(90, PriceTagClass.Cheap, 80, notApplicable: true), Options);

        verdict.FiredRuleId.Should().Be(VerdictRules.OutsideUniverse);
        verdict.Word.Should().Be(VerdictWord.NotScored);
    }

    [Fact]
    public void Rich_NamesThePriceAtWhichItTurnsBuy()
    {
        var rich = RichPriceTag(turnsBuyBelow: 180.5m);

        var verdict = VerdictRules.Evaluate(
            new VerdictInputs(false, Reading(85), rich, Timing(70)), Options);

        verdict.Word.Should().Be(VerdictWord.Wait);
        verdict.WaitReason.Should().Be(WaitReasons.Rich);
        verdict.Rules.Single(r => r.Id == VerdictRules.Rich).Description.Should().Contain("180.5");
    }

    [Fact]
    public void MissingReading_IsPublishedAsNullActual_AndNeverMeetsAComparison()
    {
        var verdict = VerdictRules.Evaluate(Inputs(null, PriceTagClass.Cheap, 60), Options);

        var strongBuy = verdict.Rules.Single(r => r.Id == VerdictRules.StrongBuy);
        strongBuy.Matched.Should().BeFalse();
        strongBuy.Conditions.Single(c => c.Axis == VerdictAxis.Business).Actual.Should().BeNull();
        strongBuy.Conditions.Single(c => c.Axis == VerdictAxis.Business).Met.Should().BeFalse();
    }

    [Fact]
    public void ThresholdsComeFromOptions()
    {
        var strict = new VerdictOptions { RulesVersion = 4, BuyBusinessAtLeast = 80 };

        var verdict = VerdictRules.Evaluate(Inputs(60, PriceTagClass.Cheap, 60), strict);

        verdict.Word.Should().Be(VerdictWord.Wait);
        verdict.RulesVersion.Should().Be(4);
        verdict.Rules.Single(r => r.Id == VerdictRules.Buy).Conditions[0].Threshold.Should().Be("80");
    }

    [Fact]
    public void Values_AreFormattedWithTheInvariantCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("uk-UA");
            var verdict = VerdictRules.Evaluate(
                new VerdictInputs(false, Reading(78), RichPriceTag(180.5m), Timing(60)), Options);

            verdict.Rules.Single(r => r.Id == VerdictRules.Rich).Description.Should().Contain("180.5").And.NotContain("180,5");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Evaluate_IsDeterministic()
    {
        var inputs = Inputs(78, PriceTagClass.Cheap, 60);

        VerdictRules.Evaluate(inputs, Options).Should().BeEquivalentTo(VerdictRules.Evaluate(inputs, Options));
    }

    [Fact]
    public void RulesVersion_IsThree()
    {
        Options.RulesVersion.Should().Be(3);
    }

    [Theory]
    [MemberData(nameof(Calibration))]
    public void EveryWait_NamesItsReason_AndNoOtherWordDoes(
        string name, int? business, PriceTagClass priceTag, int? timing, string expectedRule, VerdictWord expectedWord)
    {
        _ = expectedRule;
        var verdict = VerdictRules.Evaluate(Inputs(business, priceTag, timing), Options);

        if (expectedWord == VerdictWord.Wait)
        {
            verdict.WaitReason.Should().NotBeNullOrEmpty(name);
            WaitReasons.Label(verdict.WaitReason).Should().NotBeNullOrEmpty(name);
        }
        else
        {
            verdict.WaitReason.Should().BeNull(name);
        }
    }

    [Theory]
    [InlineData(VerdictRules.BusinessUnread, WaitReasons.BusinessUnread, "Business not read")]
    [InlineData(VerdictRules.BusinessMiddling, WaitReasons.BusinessMiddling, "Business middling")]
    [InlineData(VerdictRules.PriceUnread, WaitReasons.PriceUnread, "Price tag not read")]
    [InlineData(VerdictRules.Rich, WaitReasons.Rich, "Price is rich")]
    public void NamedWaits_MapRuleToReasonAndLabel(string ruleId, string reason, string label)
    {
        var row = Calibration.First(r => (string)r[4] == ruleId);
        var verdict = VerdictRules.Evaluate(Inputs((int?)row[1], (PriceTagClass)row[2], (int?)row[3]), Options);

        verdict.WaitReason.Should().Be(reason);
        WaitReasons.Label(verdict.WaitReason).Should().Be(label);
    }

    [Fact]
    public void AnUnknownWaitReasonCode_HasNoLabel()
    {
        WaitReasons.Label("nope").Should().BeNull();
        WaitReasons.Label(null).Should().BeNull();
        WaitReasons.Label(WaitReasons.ShortOfBuyBar).Should().Be("Short of the BUY bar");
    }

    [Fact]
    public void PriceLens_IsThePriceTagBasis_AndNullWhenNothingWasRead()
    {
        var dcf = VerdictRules.Evaluate(
            new VerdictInputs(false, Reading(78), PriceTag(PriceTagClass.Cheap, PriceTagBases.DcfAndPeers), Timing(60)), Options);
        var none = VerdictRules.Evaluate(Inputs(78, PriceTagClass.Unread, 60), Options);

        dcf.PriceLens.Should().Be(PriceTagBases.DcfAndPeers);
        none.PriceLens.Should().BeNull();
    }

    private static VerdictInputs Inputs(int? business, PriceTagClass priceTag, int? timing, bool notApplicable = false) =>
        new(
            notApplicable,
            Reading(business),
            PriceTag(priceTag, priceTag == PriceTagClass.Unread ? PriceTagBases.None : PriceTagBases.DcfAndPeers),
            Timing(timing));

    private static BusinessReading Reading(int? score) =>
        score is null ? BusinessReading.Unread("fewer than three checks could be read") : new BusinessReading(score, [], 3, null, null);

    private static PriceTagReading PriceTag(PriceTagClass cls, string basis) =>
        new(cls, basis, 100m, null, null, null, null, null, null, null, "USD", $"price tag {cls}");

    private static PriceTagReading RichPriceTag(decimal turnsBuyBelow) =>
        new(PriceTagClass.Rich, PriceTagBases.DcfAndPeers, 260m, 120m, 150m, 120m, 150m, 140m, null, turnsBuyBelow, "USD",
            "price 260 is at least 1.2 times the high end 150");

    private static TimingReading Timing(int? score) =>
        score is null
            ? new TimingReading(null, null, TimingNotes.Unread, "no structure score")
            : new TimingReading(score, "Normal", score < 30 ? TimingNotes.Falling : TimingNotes.Steady, "structure");

    private static bool ReCheck(VerdictCondition c)
    {
        if (c.Operator == VerdictOperator.IsMissing)
        {
            return c.Actual is null;
        }

        if (c.Actual is null)
        {
            return false;
        }

        return c.Operator switch
        {
            VerdictOperator.Is => c.Actual == c.Threshold,
            VerdictOperator.IsNot => c.Actual != c.Threshold,
            VerdictOperator.IsOneOf => c.Threshold!.Split('|').Contains(c.Actual),
            _ => CompareNumbers(c.Operator, Parse(c.Actual), Parse(c.Threshold!)),
        };
    }

    private static bool CompareNumbers(VerdictOperator op, decimal actual, decimal threshold) => op switch
    {
        VerdictOperator.LessThan => actual < threshold,
        VerdictOperator.GreaterThan => actual > threshold,
        VerdictOperator.AtLeast => actual >= threshold,
        VerdictOperator.AtMost => actual <= threshold,
        _ => throw new ArgumentOutOfRangeException(nameof(op), op, null),
    };

    private static decimal Parse(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);
}
