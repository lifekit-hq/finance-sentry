namespace FinanceSentry.Modules.Research.Tests.Unit;

using FinanceSentry.Modules.Research.Application.Validation;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Exceptions;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;
using FluentAssertions;
using Xunit;

/// <summary>
/// #1571 (bug 4): a trigger could be saved already in breach (a revenue trigger saved at -5%), so the
/// monitor's next run broke the thesis on a condition the owner never watched it cross. The save path now
/// evaluates what the save adds or changes against current data and refuses on a breach — the data half of
/// the gate whose structural half is <see cref="ThesisTriggerVocabulary"/>.
///
/// The guard is pure: the save path fetches and evaluates (<see cref="ThesisBreakEvaluator"/>), the guard
/// decides. Two rules, both here: WHICH triggers a save may be refused for, and WHAT refuses.
/// </summary>
public sealed class ThesisTriggerBreachGuardTests
{
    private static readonly ThesisInvalidationTrigger RevenueYoy = new(
        ThesisMetric.RevenueYoy, ThesisTriggerDirection.LessThan, 0m, ProxyTicker: "MU", ConsecutivePeriods: 2);

    private static readonly ThesisInvalidationTrigger GrossMargin = new(
        ThesisMetric.GrossMargin, ThesisTriggerDirection.LessThan, 0.35m, ProxyTicker: "MU");

    private static TriggerVerdict.Breached Breach(string metric = ThesisMetric.RevenueYoy) =>
        new(metric, [-0.05m], ["2026Q2"], 0m, ThesisTriggerDirection.LessThan);

    // ── Which triggers a save may be refused for ──────────────────────────────────────────────────

    [Fact]
    public void AddedOrChanged_OnCreate_IsEveryTrigger()
    {
        ThesisTriggerBreachGuard.AddedOrChanged([], [RevenueYoy, GrossMargin])
            .Should().Equal(RevenueYoy, GrossMargin);
    }

    [Fact]
    public void AddedOrChanged_SkipsATriggerTheSaveLeavesUntouched()
    {
        // A thesis whose stored trigger is legitimately in breach must stay editable: re-checking an
        // unchanged trigger would make every later save of that thesis impossible.
        ThesisTriggerBreachGuard.AddedOrChanged([RevenueYoy, GrossMargin], [RevenueYoy, GrossMargin])
            .Should().BeEmpty();
    }

    [Fact]
    public void AddedOrChanged_PicksUpATriggerAddedBesideAnUnchangedOne()
    {
        ThesisTriggerBreachGuard.AddedOrChanged([RevenueYoy], [RevenueYoy, GrossMargin])
            .Should().Equal(GrossMargin);
    }

    [Fact]
    public void AddedOrChanged_PicksUpARetunedThreshold()
    {
        var retuned = RevenueYoy with { Threshold = -0.10m };

        ThesisTriggerBreachGuard.AddedOrChanged([RevenueYoy], [retuned]).Should().Equal(retuned);
    }

    [Fact]
    public void AddedOrChanged_PicksUpAWidenedWindowOrACadenceChange()
    {
        var longer = RevenueYoy with { ConsecutivePeriods = 3 };
        var annual = RevenueYoy with { PeriodType = ThesisPeriodType.Annual };

        ThesisTriggerBreachGuard.AddedOrChanged([RevenueYoy], [longer]).Should().Equal(longer);
        ThesisTriggerBreachGuard.AddedOrChanged([RevenueYoy], [annual]).Should().Equal(annual);
    }

    [Fact]
    public void AddedOrChanged_TreatsReorderingAsNoChange()
    {
        ThesisTriggerBreachGuard.AddedOrChanged([RevenueYoy, GrossMargin], [GrossMargin, RevenueYoy])
            .Should().BeEmpty();
    }

    // ── What refuses the save ─────────────────────────────────────────────────────────────────────

    [Fact]
    public void EnsureNotAlreadyBreached_RefusesABreachingTrigger_NamingWhatItObserved()
    {
        var act = () => ThesisTriggerBreachGuard.EnsureNotAlreadyBreached([Breach()]);

        var refusal = act.Should().Throw<ThesisTriggerAlreadyBreachedException>().Which;
        refusal.StatusCode.Should().Be(422);
        refusal.ErrorCode.Should().Be("THESIS_TRIGGER_ALREADY_BREACHED");
        refusal.Message.Should().Contain(ThesisMetric.RevenueYoy)
            .And.Contain("-0.05", "the owner has to see what the trigger is already past")
            .And.Contain("2026Q2");
    }

    [Fact]
    public void EnsureNotAlreadyBreached_AllowsASaveWhoseTriggersHold()
    {
        var act = () => ThesisTriggerBreachGuard.EnsureNotAlreadyBreached([new TriggerVerdict.Held(), new TriggerVerdict.Held()]);

        act.Should().NotThrow();
    }

    [Fact]
    public void EnsureNotAlreadyBreached_AllowsASaveTheDataCannotEvaluate()
    {
        // Missing fundamentals, no price history, an unsupported proxy: a data gap must never block the
        // owner from writing down a thesis. The monitor reports the gap on its own run.
        var act = () => ThesisTriggerBreachGuard.EnsureNotAlreadyBreached(
        [
            new TriggerVerdict.NonEvaluable(NonEvaluableReason.NoFundamentals),
            new TriggerVerdict.NonEvaluable(NonEvaluableReason.InsufficientPeriods),
        ]);

        act.Should().NotThrow();
    }

    [Fact]
    public void EnsureNotAlreadyBreached_AllowsASaveWithNothingToCheck()
    {
        var act = () => ThesisTriggerBreachGuard.EnsureNotAlreadyBreached([]);

        act.Should().NotThrow();
    }

    [Fact]
    public void EnsureNotAlreadyBreached_RefusesOnTheFirstBreach_WhateverHoldsBesideIt()
    {
        var act = () => ThesisTriggerBreachGuard.EnsureNotAlreadyBreached(
            [new TriggerVerdict.Held(), Breach(ThesisMetric.GrossMargin), Breach()]);

        act.Should().Throw<ThesisTriggerAlreadyBreachedException>()
            .Which.Message.Should().Contain(ThesisMetric.GrossMargin);
    }
}
