namespace FinanceSentry.Modules.Research.Tests.ThesisMonitor;

using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;
using FluentAssertions;
using Xunit;

/// <summary>
/// A growth trigger reads no rate off a zero or negative prior year, the same positive-base rule as the dossier's
/// growth checks. Before the fix the monitor divided by the prior value whatever its sign: GRAB's annual diluted EPS
/// went from -0.03 to 0.06 (20-F, read live from SEC EDGAR on 2026-12-24), an eps_yoy lessThan 0 trigger read -3,
/// a 300 percent fall, and broke the thesis although earnings had turned from a loss to a profit.
/// </summary>
public sealed class ThesisBreakEvaluatorGrowthBaseTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static FundamentalFact GrabYear(int fiscalYear, decimal dilutedEps)
        => new(
            "GRAB", "DilutedEPS", "Diluted earnings (loss) per share", "USD/shares", dilutedEps,
            new DateOnly(fiscalYear, 12, 31), "FY", fiscalYear, "20-F", FundamentalFact.IfrsTaxonomy);

    // Loss to profit: FY2024 -0.03 to FY2025 0.06 would read -3. Narrowing loss: FY2021 -6.39 to FY2022 -0.44
    // would read -0.93, a fall, although the loss shrank. Zero prior: the boundary of the rule.
    [Theory]
    [InlineData(2025, 0.06, -0.03)]
    [InlineData(2022, -0.44, -6.39)]
    [InlineData(2025, 0.06, 0)]
    public void EpsYoy_OffANonPositivePriorYear_IsNonEvaluableNonPositiveBase(int fiscalYear, decimal current, decimal prior)
    {
        var facts = new List<FundamentalFact> { GrabYear(fiscalYear, current), GrabYear(fiscalYear - 1, prior) };
        var trigger = new ThesisInvalidationTrigger(
            ThesisMetric.EpsYoy, ThesisTriggerDirection.LessThan, 0m, PeriodType: ThesisPeriodType.Annual);

        var verdict = ThesisBreakEvaluator.Evaluate(trigger, CreatedAt, facts, []);

        verdict.Should().BeOfType<TriggerVerdict.NonEvaluable>()
            .Which.Reason.Should().Be("non_positive_base");
    }
}
