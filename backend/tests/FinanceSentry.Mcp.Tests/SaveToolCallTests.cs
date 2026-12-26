using System.Text.Json;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Mcp.Abstractions;
using FinanceSentry.Mcp.Middleware;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Commands;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Risk.Application.Commands;
using FinanceSentry.Modules.Risk.Application.Queries;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Moq;
using Xunit;

namespace FinanceSentry.Mcp.Tests;

/// <summary>
/// save_risk_rules and save_ips through the SDK's own tool call, with the JSON a model sends. The defect these guard:
/// a save naming one confirmed value could not keep the rest. save_risk_rules had no way to drop one rule, and save_ips
/// required goals, horizon, tolerance, allocation targets and exclusions on every call and turned omitted lists into
/// empty ones. The handlers' merge with the current version is owned by SaveRiskRuleSetCommandTests and
/// SaveIpsCommandTests; these own what the tool hands the handler.
/// </summary>
public sealed class SaveToolCallTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    [Fact]
    public async Task A_risk_rules_call_naming_one_limit_and_a_clear_passes_every_other_rule_as_omitted()
    {
        SaveRiskRuleSetCommand? received = null;
        var save = new Mock<ICommandHandler<SaveRiskRuleSetCommand, RiskRuleSetDto>>();
        save.Setup(h => h.Handle(It.IsAny<SaveRiskRuleSetCommand>(), It.IsAny<CancellationToken>()))
            .Callback<SaveRiskRuleSetCommand, CancellationToken>((command, _) => received = command)
            .ReturnsAsync(SavedRules);

        var result = await Call("save_risk_rules", save.Object, new { maxLossPerThesisPct = 0.15m, clear = new[] { "minCashBufferPct" } });

        result.IsError.Should().NotBe(true);
        received.Should().NotBeNull();
        received!.UserId.Should().Be(UserId);
        received.MaxLossPerThesisPct.Should().Be(0.15m);
        received.Clear.Should().Equal("minCashBufferPct");
        received.MaxPositionWeightPct.Should().BeNull();
        received.MaxSleeveWeightPct.Should().BeNull();
        received.MinCashBufferPct.Should().BeNull();
        received.MaxNewPositionPct.Should().BeNull();
        received.TurnoverBudgetPerQuarter.Should().BeNull();
    }

    [Fact]
    public async Task A_policy_call_naming_only_the_cushion_and_a_clear_passes_every_other_value_as_omitted()
    {
        SaveIpsCommand? received = null;
        var save = new Mock<ICommandHandler<SaveIpsCommand, IpsDto>>();
        save.Setup(h => h.Handle(It.IsAny<SaveIpsCommand>(), It.IsAny<CancellationToken>()))
            .Callback<SaveIpsCommand, CancellationToken>((command, _) => received = command)
            .ReturnsAsync(SavedStatement);

        var result = await Call("save_ips", save.Object, new { emergencyCushionUsd = 15_000m, clear = new[] { "sellDiscipline" } });

        result.IsError.Should().NotBe(true);
        received.Should().NotBeNull();
        received!.UserId.Should().Be(UserId);
        received.EmergencyCushionUsd.Should().Be(15_000m);
        received.Clear.Should().Equal("sellDiscipline");
        received.Goals.Should().BeNull();
        received.PrimaryHorizonYears.Should().BeNull();
        received.RiskTolerance.Should().BeNull();
        received.AllocationTargets.Should().BeNull();
        received.Exclusions.Should().BeNull();
        received.RebalancingRule.Should().BeNull();
        received.ContributionPlan.Should().BeNull();
        received.SellDiscipline.Should().BeNull();
        received.CoolingOffDays.Should().BeNull();
        received.ReviewCadence.Should().BeNull();
    }

    private static async Task<CallToolResult> Call<THandler>(
        string toolName, THandler handler, object arguments)
        where THandler : class
    {
        await using var services = new ServiceCollection()
            .AddSingleton(handler)
            .AddSingleton<IIdentityResolver>(new FakeIdentityResolver { ResolvedUserId = UserId })
            .BuildServiceProvider();
        var json = JsonSerializer.SerializeToElement(arguments)
            .EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());

        return await RegisteredTool(toolName).InvokeAsync(TestRequestContext.ForToolCall(toolName, services, json));
    }

    private static McpServerTool RegisteredTool(string name)
    {
        var services = new ServiceCollection();
        services.AddMcpServer().WithFinanceSentryTools(McpServiceRegistration.McpAssembly);
        return services.BuildServiceProvider()
            .GetRequiredService<IOptions<McpServerOptions>>()
            .Value.ToolCollection!.Single(t => t.ProtocolTool.Name == name);
    }

    private static readonly RiskRuleSetDto SavedRules = new(
        UserId, Version: 2, MaxPositionWeightPct: 0.30m, MaxSleeveWeightPct: null, MinCashBufferPct: null,
        MaxLossPerThesisPct: 0.15m, MaxNewPositionPct: null, TurnoverBudgetPerQuarter: null, DateTimeOffset.UtcNow);

    private static readonly IpsDto SavedStatement = new(
        Guid.NewGuid(), Version: 2, IsCurrent: true, [], PrimaryHorizonYears: 15, EmergencyCushionUsd: 15_000m,
        RiskTolerance: 4, RiskCapacity: 3, MaxDrawdownTolerancePct: 30m, RiskMeasuredAt: null,
        AllocationTargets: [], RebalancingRule.Default, ContributionPlan: null, SellDiscipline: null, CoolingOffDays: 90,
        Exclusions: [], ReviewCadence: "quarterly", LastReviewedAt: null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
}
