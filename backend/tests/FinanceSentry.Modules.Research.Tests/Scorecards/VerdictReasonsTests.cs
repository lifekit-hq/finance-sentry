namespace FinanceSentry.Modules.Research.Tests.Scorecards;

using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FluentAssertions;
using Xunit;

/// <summary>
/// The verdict block's reasons and its "turns BUY when" line are derived from the rule table the evaluator returned:
/// one reason per reading (Business, price tag, timing) with the value against the bar, nothing model-written, and no rule
/// or threshold of their own.
/// </summary>
public sealed class VerdictReasonsTests
{
    private static readonly VerdictOptions Options = new();

    [Fact]
    public void Explain_ScoredName_GivesBusinessPriceTagAndTimingInFixedOrder()
    {
        var explanation = Explain(Reading(78), Tag(PriceTagClass.Cheap), Timing(60));

        explanation.Reasons.Select(r => r.Axis).Should().Equal("Business", "PriceTag", "Timing");
    }

    [Fact]
    public void Explain_StrongBuy_BothReadingsPass_AndHasNoTurnsBuyLine()
    {
        var explanation = Explain(Reading(78), Tag(PriceTagClass.Cheap), Timing(60));

        explanation.Reasons[0].Status.Should().Be(VerdictReasonStatus.Pass);
        explanation.Reasons[0].Text.Should().Be("Business 78 clears the BUY bar of 50 and the STRONG BUY bar of 70.");
        explanation.Reasons[0].Decisive.Should().BeTrue();
        explanation.Reasons[1].Status.Should().Be(VerdictReasonStatus.Pass);
        explanation.Reasons[1].Text.Should().Be("Price tag Cheap: price 100 is below 0.8 times the low end 150.");
        explanation.TurnsBuyWhen.Should().BeNull("a name that is already BUY or better has nothing to turn");
    }

    [Fact]
    public void Explain_Timing_IsANoteThatDecidesNothing_WhateverItReads()
    {
        foreach (var timing in new[] { Timing(5), Timing(null), Timing(90) })
        {
            var reason = Explain(Reading(78), Tag(PriceTagClass.Cheap), timing).Reasons[2];

            reason.Status.Should().Be(VerdictReasonStatus.NotApplicable);
            reason.Decisive.Should().BeFalse();
            reason.Text.Should().StartWith("Timing:").And.EndWith("A timing note decides no word.");
        }
    }

    [Fact]
    public void Explain_Buy_ShowsTheStrongBuyBarItMissed()
    {
        var explanation = Explain(Reading(60), Tag(PriceTagClass.Cheap), Timing(60));

        explanation.Reasons[0].Text.Should().Be("Business 60 clears the BUY bar of 50.");
        explanation.TurnsBuyWhen.Should().BeNull();
    }

    [Fact]
    public void Explain_RichWait_NamesThePriceAtWhichItTurnsBuy()
    {
        var explanation = Explain(Reading(80), Tag(PriceTagClass.Rich, turnsBuyBelow: 180m, price: 260m), Timing(60));

        explanation.Reasons[1].Status.Should().Be(VerdictReasonStatus.Fail);
        explanation.Reasons[1].Decisive.Should().BeTrue("the Rich price is what names this WAIT");
        explanation.Reasons[1].Text.Should().NotContain("turns BUY", "the price at which it turns BUY has one home, TurnsBuyWhen");
        explanation.TurnsBuyWhen.Should().Be("the price falls below 180 (reads 260)");
    }

    // FIS-100 reason fix: the trail says why the price tag is unread, without moving the word.
    [Fact]
    public void Explain_UnreadPriceTag_ShowsTheDcfsReason()
    {
        var tag = PriceTagScorer.Read(
            new PriceTagInputs(100m, false, "USD", null, null, null, null, null, null, "NO_OPERATING_PROFIT", null, null), Options);

        var explanation = Explain(Reading(80), tag, Timing(60));

        explanation.Reasons[1].Status.Should().Be(VerdictReasonStatus.Missing);
        explanation.Reasons[1].Text.Should().Contain("the DCF: no operating profit");
    }

    [Fact]
    public void Explain_MiddlingBusiness_NamesTheBarAndWhatItWouldTake()
    {
        var explanation = Explain(Reading(39), Tag(PriceTagClass.Cheap), Timing(60));

        explanation.Reasons[0].Status.Should().Be(VerdictReasonStatus.Fail);
        explanation.Reasons[0].Text.Should().Be("Business 39 is below the BUY bar of 50.");
        explanation.Reasons[0].Decisive.Should().BeTrue();
        explanation.TurnsBuyWhen.Should().Be("Business reaches 50 (reads 39)");
    }

    [Fact]
    public void Explain_WeakBusinessAndRichPrice_ListsBothInTheTurnsBuyLine()
    {
        var explanation = Explain(Reading(45), Tag(PriceTagClass.Rich, turnsBuyBelow: 90m, price: 130m), Timing(60));

        explanation.TurnsBuyWhen.Should().Be("Business reaches 50 (reads 45) and the price falls below 90 (reads 130)");
    }

    [Fact]
    public void Explain_Avoid_FlagsTheAvoidLine_AndStillShowsThePriceTag()
    {
        var explanation = Explain(Reading(9), Tag(PriceTagClass.Cheap), Timing(80));

        explanation.Reasons[0].Text.Should().Be("Business 9 is below the AVOID line of 30.");
        explanation.Reasons[0].Decisive.Should().BeTrue();
        explanation.Reasons[1].Status.Should().Be(VerdictReasonStatus.Pass);
        explanation.TurnsBuyWhen.Should().Be("Business reaches 50 (reads 9)");
    }

    [Fact]
    public void Explain_CappedBusiness_SaysWhyItWasHeldBelowFifty()
    {
        var capped = new BusinessReading(40, [], 3, BusinessScorer.StrengthFailedCap, null);

        var explanation = Explain(capped, Tag(PriceTagClass.Cheap), Timing(60));

        explanation.Reasons[0].Text.Should().Be(
            "Business 40 is below the BUY bar of 50. It was held below 50 because the Strength check failed.");
    }

    [Fact]
    public void Explain_UnreadBusiness_IsMissingNotFailing()
    {
        var explanation = Explain(BusinessReading.Unread("only two checks could be read"), Tag(PriceTagClass.Cheap), Timing(60));

        explanation.Reasons[0].Status.Should().Be(VerdictReasonStatus.Missing);
        explanation.Reasons[0].Text.Should().Contain("only two checks could be read");
        explanation.TurnsBuyWhen.Should().Be("Business can be read");
    }

    [Fact]
    public void Explain_UnreadPriceTag_IsMissingAndAsksForAReadablePrice()
    {
        var explanation = Explain(Reading(80), Tag(PriceTagClass.Unread), Timing(60));

        explanation.Reasons[1].Status.Should().Be(VerdictReasonStatus.Missing);
        explanation.TurnsBuyWhen.Should().Be("the price tag can be read");
    }

    [Fact]
    public void Explain_NothingRead_MarksBusinessAndPriceTagMissing()
    {
        var verdict = VerdictRules.Evaluate(
            new VerdictInputs(false, BusinessReading.Unread("no filings"), Tag(PriceTagClass.Unread), Timing(null)), Options);

        var explanation = VerdictReasons.Explain(verdict);

        verdict.FiredRuleId.Should().Be(VerdictRules.NoAxisData);
        explanation.Reasons.Where(r => r.Axis != "Timing").Should().OnlyContain(r => r.Status == VerdictReasonStatus.Missing);
        explanation.TurnsBuyWhen.Should().BeNull("a name that is not scored has no BUY to turn into");
    }

    [Fact]
    public void Explain_OutsideTheUniverse_GivesTheOneReason_AndNoTurnsBuyLine()
    {
        var verdict = VerdictRules.Evaluate(
            new VerdictInputs(true, Reading(85), Tag(PriceTagClass.Cheap), Timing(60)), Options);

        var explanation = VerdictReasons.Explain(verdict);

        verdict.Word.Should().Be(VerdictWord.NotScored);
        explanation.Reasons.Should().ContainSingle();
        explanation.Reasons[0].Status.Should().Be(VerdictReasonStatus.NotApplicable);
        explanation.Reasons[0].Text.Should().Contain("Not a single equity");
        explanation.TurnsBuyWhen.Should().BeNull();
    }

    [Fact]
    public void Explain_ReadsTheBarsFromOptions_NotFromConstants()
    {
        var strict = new VerdictOptions { RulesVersion = 4, BuyBusinessAtLeast = 80 };
        var verdict = VerdictRules.Evaluate(
            new VerdictInputs(false, Reading(60), Tag(PriceTagClass.Cheap), Timing(60)), strict);

        var explanation = VerdictReasons.Explain(verdict);

        explanation.Reasons[0].Text.Should().Be("Business 60 is below the BUY bar of 80.");
        explanation.TurnsBuyWhen.Should().Be("Business reaches 80 (reads 60)");
    }

    [Fact]
    public void Explain_HasNoNote_ForAnyWord()
    {
        Explain(Reading(9), Tag(PriceTagClass.Cheap), Timing(80)).Note.Should().BeNull();
        Explain(Reading(78), Tag(PriceTagClass.Cheap), Timing(5)).Note.Should().BeNull();
    }

    [Fact]
    public void Explain_IsDeterministic()
    {
        var verdict = VerdictRules.Evaluate(
            new VerdictInputs(false, Reading(39), Tag(PriceTagClass.Cheap), Timing(60)), Options);

        VerdictReasons.Explain(verdict).Should().BeEquivalentTo(VerdictReasons.Explain(verdict));
    }

    private static VerdictExplanation Explain(BusinessReading business, PriceTagReading tag, TimingReading timing) =>
        VerdictReasons.Explain(VerdictRules.Evaluate(new VerdictInputs(false, business, tag, timing), Options));

    private static BusinessReading Reading(int score) => new(score, [], 3, null, null);

    private static PriceTagReading Tag(PriceTagClass cls, decimal? turnsBuyBelow = null, decimal price = 100m) =>
        cls == PriceTagClass.Unread
            ? new PriceTagReading(cls, PriceTagBases.None, null, null, null, null, null, null, null, null, null, "no fair value could be read")
            : new PriceTagReading(
                cls, PriceTagBases.DcfAndPeers, price, 150m, 200m, 150m, 200m, 170m, null, turnsBuyBelow, "USD",
                cls == PriceTagClass.Cheap ? "price 100 is below 0.8 times the low end 150" : "price is far above the range");

    private static TimingReading Timing(int? score) =>
        score is null
            ? new TimingReading(null, null, TimingNotes.Unread, "no structure score.")
            : new TimingReading(score, "Normal", score < 30 ? TimingNotes.Falling : TimingNotes.Steady, "adjusted structure read.");
}
