namespace FinanceSentry.Modules.Research.Tests;

using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Commands;
using FinanceSentry.Modules.Research.Domain;
using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

/// <summary>
/// A policy save changes only what it passes. The defect these guard: a save of one confirmed value, such as the
/// emergency cushion, wrote a version from the passed fields alone and reset the sell discipline, the rebalancing
/// rule and the quarterly review cadence to their defaults. Dropping a value takes an explicit clear.
/// </summary>
public sealed class SaveIpsCommandTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Measured = Now.AddDays(-40);

    private readonly Guid _userId = Guid.NewGuid();
    private readonly InMemoryIpsRepository _repo = new();

    [Fact]
    public async Task An_amendment_naming_only_the_cushion_keeps_every_other_recorded_value()
    {
        _repo.Seed(Recorded());

        var saved = await Save(Amendment() with { EmergencyCushionUsd = 15_000m });

        saved.Version.Should().Be(2);
        saved.EmergencyCushionUsd.Should().Be(15_000m);
        saved.Goals.Should().Equal(new InvestmentGoal("House deposit", 60_000m, new DateOnly(2030, 6, 1), "High"));
        saved.PrimaryHorizonYears.Should().Be(15);
        saved.RiskTolerance.Should().Be(4);
        saved.RiskCapacity.Should().Be(3);
        saved.MaxDrawdownTolerancePct.Should().Be(30m);
        saved.RiskMeasuredAt.Should().Be(Measured, "no risk figure changed, so the measurement date carries forward");
        saved.AllocationTargets.Should().Equal(
            new AllocationTarget("Equity", 70m, 60m, 80m), new AllocationTarget("Crypto", 10m, 5m, 15m));
        saved.Exclusions.Should().Equal("tobacco");
        saved.SellDiscipline.Should().Be("Trim a position above its band; exit when the thesis breaks.");
        saved.RebalancingRule.Should().Be(new RebalancingRule(10m, 20m, "quarterly", false));
        saved.ContributionPlan.Should().Be(new ContributionPlan(500m, "monthly"));
        saved.CoolingOffDays.Should().Be(30);
        saved.ReviewCadence.Should().Be("quarterly");
    }

    [Fact]
    public async Task Clearing_values_unsets_the_ones_without_a_default_and_returns_the_rest_to_their_defaults()
    {
        _repo.Seed(Recorded());
        var defaults = new InvestmentPolicyStatement();

        var saved = await Save(Amendment() with
        {
            Clear = ["emergencyCushionUsd", "contributionPlan", "sellDiscipline", "rebalancingRule", "coolingOffDays", "reviewCadence"],
        });

        saved.EmergencyCushionUsd.Should().BeNull();
        saved.ContributionPlan.Should().BeNull();
        saved.SellDiscipline.Should().BeNull();
        saved.RebalancingRule.Should().Be(defaults.RebalancingRule);
        saved.CoolingOffDays.Should().Be(defaults.CoolingOffDays);
        saved.ReviewCadence.Should().Be(defaults.ReviewCadence);
        saved.Exclusions.Should().Equal("tobacco");
    }

    [Fact]
    public async Task An_empty_list_passed_empties_that_list_and_keeps_the_others()
    {
        _repo.Seed(Recorded());

        var saved = await Save(Amendment() with { Exclusions = [] });

        saved.Exclusions.Should().BeEmpty();
        saved.Goals.Should().ContainSingle();
        saved.AllocationTargets.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_value_both_passed_and_cleared_is_refused_and_nothing_is_saved()
    {
        _repo.Seed(Recorded());

        var act = () => Save(Amendment() with { SellDiscipline = "Hold through drawdowns.", Clear = ["sellDiscipline"] });

        await act.Should().ThrowAsync<IpsValidationException>().WithMessage("*sellDiscipline*");
        _repo.Versions.Should().ContainSingle();
    }

    // #700: risk capacity and drawdown tolerance change only by a re-measurement, so an amendment cannot drop the
    // enforced drawdown threshold.
    [Fact]
    public async Task A_clear_naming_the_drawdown_tolerance_is_refused_and_nothing_is_saved()
    {
        _repo.Seed(Recorded());

        var act = () => Save(Amendment() with { Clear = ["maxDrawdownTolerancePct"] });

        await act.Should().ThrowAsync<IpsValidationException>().WithMessage("*record_risk_remeasurement*");
        _repo.Versions.Should().ContainSingle();
    }

    [Fact]
    public async Task A_first_statement_without_its_horizon_is_refused_and_nothing_is_saved()
    {
        var act = () => Save(new SaveIpsCommand(
            _userId, [], PrimaryHorizonYears: null, null, RiskTolerance: 3, null, null, [], null, null, null, null, [], null));

        await act.Should().ThrowAsync<IpsValidationException>().WithMessage("*missing: primaryHorizonYears*");
        _repo.Versions.Should().BeEmpty();
    }

    private Task<IpsDto> Save(SaveIpsCommand command)
        => new SaveIpsCommandHandler(_repo, new FakeTimeProvider(Now)).Handle(command, default);

    private SaveIpsCommand Amendment() => new(
        _userId, null, null, null, null, null, null, null, null, null, null, null, null, null);

    private InvestmentPolicyStatement Recorded() => new()
    {
        UserId = _userId,
        Version = 1,
        IsCurrent = true,
        Goals = [new InvestmentGoal("House deposit", 60_000m, new DateOnly(2030, 6, 1), "High")],
        PrimaryHorizonYears = 15,
        EmergencyCushionUsd = 10_000m,
        RiskTolerance = 4,
        RiskCapacity = 3,
        MaxDrawdownTolerancePct = 30m,
        RiskMeasuredAt = Measured,
        AllocationTargets = [new AllocationTarget("Equity", 70m, 60m, 80m), new AllocationTarget("Crypto", 10m, 5m, 15m)],
        RebalancingRule = new RebalancingRule(10m, 20m, "quarterly", false),
        ContributionPlan = new ContributionPlan(500m, "monthly"),
        SellDiscipline = "Trim a position above its band; exit when the thesis breaks.",
        CoolingOffDays = 30,
        Exclusions = ["tobacco"],
        ReviewCadence = "quarterly",
        CreatedAt = Now.AddYears(-1),
    };
}
