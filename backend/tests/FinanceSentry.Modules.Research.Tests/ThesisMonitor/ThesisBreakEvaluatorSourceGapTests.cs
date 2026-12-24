namespace FinanceSentry.Modules.Research.Tests.ThesisMonitor;

using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;
using FinanceSentry.Modules.Research.Infrastructure.Sources;
using FluentAssertions;
using Xunit;

/// <summary>
/// Yahoo stopped serving diluted EPS for every symbol in December 2026, and a trigger reading it on Yahoo's quarters
/// was reported as no_fundamentals although the name's other lines were there. A source that serves a name's
/// statements on a basis but not the line a trigger reads must name that gap (concept_not_reported).
/// Yahoo's recorded answers to the source's own query (<c>Unit/Fixtures/Yahoo/</c>): GRAB on 2026-10-07, when its
/// quarters still carried diluted EPS, and on 2026-12-24, when they did not; HSBA.L (HSBC's London line, which no
/// EDGAR taxonomy covers) on 2026-12-24, a bank whose answer has revenue, net income and equity but no gross profit,
/// operating income or EPS on either basis.
/// </summary>
public sealed class ThesisBreakEvaluatorSourceGapTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly string FixtureDir = Path.Combine(AppContext.BaseDirectory, "Unit", "Fixtures", "Yahoo");

    [Theory]
    [InlineData(ThesisMetric.DilutedEps)]
    [InlineData(ThesisMetric.EpsYoy)]
    public void QuarterlyEpsTrigger_OnYahooQuartersWithoutEps_IsConceptNotReported(string metric)
    {
        var facts = Yahoo("GRAB", "GRAB-fundamentals-timeseries-2026-12-24.json");
        var trigger = new ThesisInvalidationTrigger(metric, ThesisTriggerDirection.LessThan, 0m);

        var verdict = ThesisBreakEvaluator.Evaluate(trigger, CreatedAt, facts, []);

        verdict.Should().Be(new TriggerVerdict.NonEvaluable(NonEvaluableReason.ConceptNotReported));
    }

    [Fact]
    public void QuarterlyEpsTrigger_OnYahooQuartersThatCarryEps_ReadsTheLatestQuarter()
    {
        var facts = Yahoo("GRAB", "GRAB-fundamentals-timeseries.json");
        var trigger = new ThesisInvalidationTrigger(ThesisMetric.DilutedEps, ThesisTriggerDirection.LessThan, 0.10m);

        var verdict = ThesisBreakEvaluator.Evaluate(trigger, CreatedAt, facts, []);

        var breach = verdict.Should().BeOfType<TriggerVerdict.Breached>().Subject;
        breach.ObservedValues.Should().Equal(0.06m);
        breach.Periods.Should().Equal("2026-06-30");
    }

    [Theory]
    [InlineData(ThesisMetric.GrossMargin, ThesisPeriodType.Quarter)]
    [InlineData(ThesisMetric.OperatingMargin, ThesisPeriodType.Quarter)]
    [InlineData(ThesisMetric.DilutedEps, ThesisPeriodType.Annual)]
    public void TriggerOnALineTheBankAnswerLacks_IsConceptNotReported(string metric, ThesisPeriodType periodType)
    {
        var facts = Yahoo("HSBA.L", "HSBA.L-fundamentals-timeseries-2026-12-24.json");
        var trigger = new ThesisInvalidationTrigger(metric, ThesisTriggerDirection.LessThan, 0m, PeriodType: periodType);

        var verdict = ThesisBreakEvaluator.Evaluate(trigger, CreatedAt, facts, []);

        verdict.Should().Be(new TriggerVerdict.NonEvaluable(NonEvaluableReason.ConceptNotReported));
    }

    private static IReadOnlyList<FundamentalFact> Yahoo(string ticker, string fixture)
        => YahooFundamentalsSource.Parse(
            File.ReadAllText(Path.Combine(FixtureDir, fixture)),
            ticker,
            YahooFundamentalsSource.DocumentUrl(ticker),
            CreatedAt);
}
