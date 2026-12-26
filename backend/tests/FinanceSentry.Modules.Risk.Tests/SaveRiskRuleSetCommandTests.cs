using FinanceSentry.Modules.Risk.Application.Commands;
using FinanceSentry.Modules.Risk.Infrastructure.Persistence.Repositories;
using FluentAssertions;
using Xunit;

namespace FinanceSentry.Modules.Risk.Tests;

public sealed class SaveRiskRuleSetCommandTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    [Fact]
    public async Task WeightOutOfRange_IsRejected()
    {
        await using var db = TestSupport.NewContext(UserId);
        var handler = new SaveRiskRuleSetCommandHandler(new RiskRuleSetRepository(db));

        var command = new SaveRiskRuleSetCommand(UserId, 1.5m, null, null, null, null, null);

        var act = () => handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<RiskRuleSetValidationException>();
    }

    [Fact]
    public async Task NegativeTurnoverBudget_IsRejected()
    {
        await using var db = TestSupport.NewContext(UserId);
        var handler = new SaveRiskRuleSetCommandHandler(new RiskRuleSetRepository(db));

        var command = new SaveRiskRuleSetCommand(UserId, null, null, null, null, null, -1);

        var act = () => handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<RiskRuleSetValidationException>();
    }

    [Fact]
    public async Task ValidSave_AppendsNewVersion_AndFlipsIsCurrent()
    {
        await using var db = TestSupport.NewContext(UserId);
        var repo = new RiskRuleSetRepository(db);
        var handler = new SaveRiskRuleSetCommandHandler(repo);

        var first = await handler.Handle(new SaveRiskRuleSetCommand(UserId, 0.25m, null, null, null, null, null), CancellationToken.None);
        first.Version.Should().Be(1);

        var second = await handler.Handle(new SaveRiskRuleSetCommand(UserId, 0.3m, null, null, null, null, null), CancellationToken.None);
        second.Version.Should().Be(2);

        var current = await repo.GetCurrentAsync(UserId);
        current!.Version.Should().Be(2);
        current.MaxPositionWeightPct.Should().Be(0.3m);
    }

    [Fact]
    public async Task AllFieldsOptional_SaveIsAccepted()
    {
        await using var db = TestSupport.NewContext(UserId);
        var handler = new SaveRiskRuleSetCommandHandler(new RiskRuleSetRepository(db));

        var command = new SaveRiskRuleSetCommand(UserId, null, null, null, null, null, null);

        var saved = await handler.Handle(command, CancellationToken.None);

        saved.Version.Should().Be(1);
        saved.MaxPositionWeightPct.Should().BeNull();
    }

    // The defect the next four guard: a save naming only new limits wrote a version from those fields alone, so the
    // saved position cap and cash floor stopped being checked. An omitted rule keeps its value; a clear drops one.
    [Fact]
    public async Task A_save_naming_only_new_limits_keeps_the_saved_position_cap_and_cash_floor()
    {
        await using var db = TestSupport.NewContext(UserId);
        var repo = new RiskRuleSetRepository(db);
        var handler = new SaveRiskRuleSetCommandHandler(repo);
        await handler.Handle(new SaveRiskRuleSetCommand(UserId, 0.30m, null, 0.10m, null, null, 6), CancellationToken.None);

        await handler.Handle(new SaveRiskRuleSetCommand(UserId, null, null, null, 0.15m, 0.05m, null), CancellationToken.None);

        var current = await repo.GetCurrentAsync(UserId);
        current!.Version.Should().Be(2);
        current.MaxPositionWeightPct.Should().Be(0.30m);
        current.MinCashBufferPct.Should().Be(0.10m);
        current.TurnoverBudgetPerQuarter.Should().Be(6);
        current.MaxLossPerThesisPct.Should().Be(0.15m);
        current.MaxNewPositionPct.Should().Be(0.05m);
        current.MaxSleeveWeightPct.Should().BeNull();
    }

    [Fact]
    public async Task Clearing_a_rule_stops_only_that_rule_being_checked()
    {
        await using var db = TestSupport.NewContext(UserId);
        var repo = new RiskRuleSetRepository(db);
        var handler = new SaveRiskRuleSetCommandHandler(repo);
        await handler.Handle(new SaveRiskRuleSetCommand(UserId, 0.30m, null, 0.10m, null, null, null), CancellationToken.None);

        await handler.Handle(
            new SaveRiskRuleSetCommand(UserId, null, null, null, null, null, null, Clear: ["minCashBufferPct"]),
            CancellationToken.None);

        var current = await repo.GetCurrentAsync(UserId);
        current!.Version.Should().Be(2);
        current.MinCashBufferPct.Should().BeNull();
        current.MaxPositionWeightPct.Should().Be(0.30m);
    }

    [Fact]
    public async Task A_rule_both_set_and_cleared_is_refused_and_nothing_is_saved()
    {
        await using var db = TestSupport.NewContext(UserId);
        var repo = new RiskRuleSetRepository(db);
        var handler = new SaveRiskRuleSetCommandHandler(repo);
        await handler.Handle(new SaveRiskRuleSetCommand(UserId, 0.30m, null, null, null, null, null), CancellationToken.None);

        var act = () => handler.Handle(
            new SaveRiskRuleSetCommand(UserId, 0.25m, null, null, null, null, null, Clear: ["maxPositionWeightPct"]),
            CancellationToken.None);

        await act.Should().ThrowAsync<RiskRuleSetValidationException>().WithMessage("*maxPositionWeightPct*");
        var current = await repo.GetCurrentAsync(UserId);
        current!.Version.Should().Be(1);
        current.MaxPositionWeightPct.Should().Be(0.30m);
    }

    [Fact]
    public async Task A_clear_naming_no_rule_is_refused_and_nothing_is_saved()
    {
        await using var db = TestSupport.NewContext(UserId);
        var repo = new RiskRuleSetRepository(db);
        var handler = new SaveRiskRuleSetCommandHandler(repo);
        await handler.Handle(new SaveRiskRuleSetCommand(UserId, 0.30m, null, null, null, null, null), CancellationToken.None);

        var act = () => handler.Handle(
            new SaveRiskRuleSetCommand(UserId, null, null, null, null, null, null, Clear: ["positionCap"]),
            CancellationToken.None);

        await act.Should().ThrowAsync<RiskRuleSetValidationException>().WithMessage("*maxPositionWeightPct*");
        (await repo.GetCurrentAsync(UserId))!.Version.Should().Be(1);
    }
}
