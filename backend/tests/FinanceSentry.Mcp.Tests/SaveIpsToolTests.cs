using System.Text.Json;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Mcp.Abstractions;
using FinanceSentry.Mcp.Middleware;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Commands;
using FinanceSentry.Modules.Research.Domain;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;
using Moq;
using Xunit;

namespace FinanceSentry.Mcp.Tests;

/// <summary>
/// save_ips through the SDK's own tool call, with the JSON a model sends. The defect this guards: the tool required
/// goals, horizon, tolerance, allocation targets and exclusions on every call and turned omitted lists into empty
/// ones, so an amendment naming one confirmed value could not keep the rest of the statement.
/// </summary>
public sealed class SaveIpsToolTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    [Fact]
    public async Task A_call_naming_only_the_cushion_and_a_clear_passes_every_other_value_as_omitted()
    {
        SaveIpsCommand? received = null;
        var save = new Mock<ICommandHandler<SaveIpsCommand, IpsDto>>();
        save.Setup(h => h.Handle(It.IsAny<SaveIpsCommand>(), It.IsAny<CancellationToken>()))
            .Callback<SaveIpsCommand, CancellationToken>((command, _) => received = command)
            .ReturnsAsync(Saved);
        await using var services = new ServiceCollection()
            .AddSingleton(save.Object)
            .AddSingleton<IIdentityResolver>(new FakeIdentityResolver { ResolvedUserId = UserId })
            .BuildServiceProvider();
        var arguments = JsonSerializer.SerializeToElement(new { emergencyCushionUsd = 15_000m, clear = new[] { "sellDiscipline" } })
            .EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());

        var result = await SaveIpsTool().InvokeAsync(TestRequestContext.ForToolCall("save_ips", services, arguments));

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

    private static McpServerTool SaveIpsTool()
    {
        var services = new ServiceCollection();
        services.AddMcpServer().WithFinanceSentryTools(McpServiceRegistration.McpAssembly);
        return services.BuildServiceProvider()
            .GetRequiredService<IOptions<McpServerOptions>>()
            .Value.ToolCollection!.Single(t => t.ProtocolTool.Name == "save_ips");
    }

    private static readonly IpsDto Saved = new(
        Guid.NewGuid(), Version: 2, IsCurrent: true, [], PrimaryHorizonYears: 15, EmergencyCushionUsd: 15_000m,
        RiskTolerance: 4, RiskCapacity: 3, MaxDrawdownTolerancePct: 30m, RiskMeasuredAt: null,
        AllocationTargets: [], RebalancingRule.Default, ContributionPlan: null, SellDiscipline: null, CoolingOffDays: 90,
        Exclusions: [], ReviewCadence: "quarterly", LastReviewedAt: null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
}
