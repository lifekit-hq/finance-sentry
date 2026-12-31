namespace FinanceSentry.Modules.Research.Tests.Scorecards;

using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FluentAssertions;
using Xunit;

public sealed class EtfVerdictReasonsTests
{
    private static readonly VerdictOptions Options = new();

    [Fact]
    public void ABuy_HasTheLookThroughAndTheTimingNote_AndNoTurnsBuyLine()
    {
        var explanation = Explain(60, 70m, 10m);

        explanation.Reasons.Select(r => r.Axis).Should().Equal("LookThrough", "Timing");
        explanation.Reasons.Single(r => r.Axis == "LookThrough").Status.Should().Be(VerdictReasonStatus.Pass);
        explanation.Reasons.Single(r => r.Axis == "LookThrough").Text
            .Should().Be("70% of the top-10 weight reads BUY or better, above the 50% BUY needs.");
        explanation.TurnsBuyWhen.Should().BeNull();
    }

    [Fact]
    public void TheFundTimingNote_IsNeverDecisive_AndSaysItDecidesNoWord()
    {
        var explanation = Explain(10, 70m, 10m);

        var timing = explanation.Reasons.Single(r => r.Axis == "Timing");
        timing.Status.Should().Be(VerdictReasonStatus.NotApplicable);
        timing.Decisive.Should().BeFalse();
        timing.Text.Should().StartWith("Fund timing:").And.EndWith("A timing note decides no word.");
    }

    [Fact]
    public void AWaitOnTheLookThrough_NamesTheShareAndWhatWouldTurnItIntoBuy()
    {
        var explanation = Explain(60, 40m, 10m);

        var lookThrough = explanation.Reasons.Single(r => r.Axis == "LookThrough");
        lookThrough.Status.Should().Be(VerdictReasonStatus.Fail);
        lookThrough.Decisive.Should().BeFalse();
        lookThrough.Text.Should().Be("40% of the top-10 weight reads BUY or better; BUY needs more than 50%.");
        explanation.TurnsBuyWhen.Should().Be("more than 50% of the top-10 weight reads BUY or better (reads 40%)");
    }

    [Fact]
    public void MissingHoldings_AreAMissingReason_NotAFailure()
    {
        var explanation = Explain(60, null, null);

        var lookThrough = explanation.Reasons.Single(r => r.Axis == "LookThrough");
        lookThrough.Status.Should().Be(VerdictReasonStatus.Missing);
        lookThrough.Text.Should().Contain("could not be read, so BUY is out of reach");
        explanation.TurnsBuyWhen.Should().Contain("top holdings can be read");
    }

    [Fact]
    public void AnAvoid_NamesTheWeightThatReadsAvoid()
    {
        var explanation = Explain(80, 5m, 80m);

        var lookThrough = explanation.Reasons.Single(r => r.Axis == "LookThrough");
        lookThrough.Text.Should().Be("80% of the top-10 weight reads AVOID, above the 50% that makes the fund AVOID.");
        lookThrough.Decisive.Should().BeTrue();
        explanation.TurnsBuyWhen.Should().NotBeNull();
    }

    [Fact]
    public void NotScored_HasNoBuyReadingAndNoTurnsBuyLine()
    {
        var explanation = Explain(null, null, null);

        explanation.Reasons.Single(r => r.Axis == "LookThrough").Status.Should().Be(VerdictReasonStatus.Missing);
        explanation.TurnsBuyWhen.Should().BeNull();
    }

    [Fact]
    public void AShortListWithCash_IsStatedOnTheVerdict_AndTheShareNamesTheWeightItIsTakenOver()
    {
        // The Roundhill Memory ETF: Yahoo lists three holdings, one of them a money-market line of 9.57% of the fund.
        var explanation = Explain(17, 0m, 0m, new LookThroughReading(3, 9.57m));

        explanation.Reasons.Single(r => r.Axis == "LookThrough").Text.Should().Be(
            "0% of the listed weight outside cash reads BUY or better; BUY needs more than 50%. "
            + "The source lists only 3 holdings, not the top 10.");
        explanation.TurnsBuyWhen.Should().Be("more than 50% of the listed weight outside cash reads BUY or better (reads 0%)");
    }

    [Fact]
    public void AFullTopTen_SaysNothingAboutTheListsLength()
    {
        var explanation = Explain(60, 40m, 10m, new LookThroughReading(10, 0m));

        explanation.Reasons.Single(r => r.Axis == "LookThrough").Text
            .Should().Be("40% of the top-10 weight reads BUY or better; BUY needs more than 50%.");
    }

    [Fact]
    public void OnlyCashListed_SaysThereIsNothingToLookThroughTo()
    {
        var explanation = Explain(60, null, null, new LookThroughReading(1, 9.57m));

        var lookThrough = explanation.Reasons.Single(r => r.Axis == "LookThrough");
        lookThrough.Status.Should().Be(VerdictReasonStatus.Missing);
        lookThrough.Text.Should().Be(
            "Look-through: every listed holding is cash, so there is nothing to look through to and BUY is out of reach. "
            + "The source lists only 1 holding, not the top 10.");
    }

    private static VerdictExplanation Explain(
        int? timing, decimal? buyShare, decimal? avoidShare, LookThroughReading? reading = null) =>
        VerdictReasons.Explain(EtfVerdictRules.Evaluate(
            new EtfVerdictInputs(
                buyShare,
                avoidShare,
                timing is null
                    ? new TimingReading(null, null, TimingNotes.Unread, "no structure score.")
                    : new TimingReading(timing, "Normal", TimingNotes.Steady, "adjusted structure steady."),
                reading),
            Options));
}
