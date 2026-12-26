using System.ComponentModel;
using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Mcp.Abstractions;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Commands;
using FinanceSentry.Modules.Research.Domain;
using Microsoft.AspNetCore.Authorization;
using ModelContextProtocol.Server;

namespace FinanceSentry.Mcp.Tools;

[McpServerToolType]
public sealed class SaveIpsTool(
    ICommandHandler<SaveIpsCommand, IpsDto> handler,
    IIdentityResolver identity)
{
    [Authorize(Policy = AuthPolicies.RequireMcpPersonalToken)]
    [McpServerTool(Name = "save_ips")]
    [Description("Creates a new version of the user's Investment Policy Statement (the written strategy). Each save supersedes the prior version and retains history — amend, don't overwrite. A save changes only what it passes: every value it omits keeps its recorded value, so an amendment passes just the confirmed changes (a list passed replaces the whole list). To drop a value, name it in clear. The first statement must pass goals, primaryHorizonYears, riskTolerance, allocationTargets and exclusions. Co-author this from the onboarding interview: only pass values the user has actually confirmed, never invented ones. On a first statement an omitted rebalancingRule is the industry-standard 5/25 rule (rebalance at 5 absolute points or 25% relative drift, annual cadence, new contributions directed to underweight sleeves first), an omitted coolingOffDays is 90 and an omitted reviewCadence is annual.")]
    public async Task<IpsDto?> ExecuteAsync(
        [Description("Funding goals — what the money is for and when it's needed. Required on the first statement; omit to keep the recorded goals, pass [] to remove them all.")] IReadOnlyList<InvestmentGoal>? goals = null,
        [Description("Primary time horizon in years. Required on the first statement; omit to keep the recorded value.")] int? primaryHorizonYears = null,
        [Description("Behavioral risk tolerance: 1 (very conservative) to 5 (very aggressive). Required on the first statement; omit to keep the recorded value.")] int? riskTolerance = null,
        [Description("Target allocation per asset class, each with min/max rebalancing bands. Required on the first statement; omit to keep the recorded targets.")] IReadOnlyList<AllocationTarget>? allocationTargets = null,
        [Description("Asset classes or tickers the user refuses to hold. Required on the first statement; omit to keep the recorded list, pass [] to remove them all.")] IReadOnlyList<string>? exclusions = null,
        [Description("Emergency cash cushion in USD. Omit to keep the recorded value; name it in clear to remove it.")] decimal? emergencyCushionUsd = null,
        [Description("Risk capacity (ability to afford risk): 1 to 5, derived from horizon + income stability. Omit to keep the recorded value.")] int? riskCapacity = null,
        [Description("Maximum drawdown the user says they can tolerate, as a percent. Omit to keep the recorded value.")] decimal? maxDrawdownTolerancePct = null,
        [Description("Rebalancing rule. Omit to keep the recorded rule (the 5/25 default on a first statement); name it in clear to go back to the 5/25 default.")] RebalancingRule? rebalancingRule = null,
        [Description("Recurring contribution plan (dollar-cost averaging). Omit to keep the recorded plan; name it in clear to remove it.")] ContributionPlan? contributionPlan = null,
        [Description("Free-form sell discipline — the rules for when to trim or exit. Omit to keep the recorded text; name it in clear to remove it.")] string? sellDiscipline = null,
        [Description("Mandatory cooling-off period in days before any allocation/fund change. Omit to keep the recorded period (90 on a first statement); name it in clear to go back to 90.")] int? coolingOffDays = null,
        [Description("Review cadence (e.g. quarterly, annual). Omit to keep the recorded cadence (annual on a first statement); name it in clear to go back to annual.")] string? reviewCadence = null,
        [Description("Values the owner drops, by parameter name, e.g. [\"sellDiscipline\"]: emergencyCushionUsd, contributionPlan and sellDiscipline become unset; rebalancingRule, coolingOffDays and reviewCadence go back to their defaults. A value cannot be both passed and cleared. Risk capacity and drawdown tolerance are never cleared: re-measure them with record_risk_remeasurement.")] IReadOnlyList<string>? clear = null,
        CancellationToken cancellationToken = default)
    {
        var effective = identity.GetUserId();
        if (effective is null)
        {
            return null;
        }

        return await handler.Handle(
            new SaveIpsCommand(
                effective.Value,
                goals,
                primaryHorizonYears,
                emergencyCushionUsd,
                riskTolerance,
                riskCapacity,
                maxDrawdownTolerancePct,
                allocationTargets,
                rebalancingRule,
                contributionPlan,
                sellDiscipline,
                coolingOffDays,
                exclusions,
                reviewCadence,
                Clear: clear),
            cancellationToken);
    }
}
