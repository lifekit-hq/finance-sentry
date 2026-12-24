using System.ComponentModel;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Mcp.Abstractions;
using FinanceSentry.Modules.Research.Application.Queries;
using ModelContextProtocol.Server;

namespace FinanceSentry.Mcp.Tools;

[McpServerToolType]
public sealed class GetThesisEvaluabilityTool(
    IQueryHandler<GetThesisEvaluabilityQuery, IReadOnlyList<ThesisEvaluabilityReport>> handler,
    IIdentityResolver identity)
{
    [McpServerTool(Name = "get_thesis_evaluability")]
    [Description(
        "Reports, per thesis, how many invalidation triggers the thesis monitor actually evaluates, as its last run "
        + "found them (monitoredAt). A trigger is evaluable only when that run produced a verdict for it; otherwise "
        + "its reason is the monitor's (no_fundamentals, concept_not_reported when the source of that period basis "
        + "serves the name but not the line the metric reads, insufficient_periods, no_price_history, ...), a structural "
        + "rejection (unsupported_metric, invalid_direction, ...), or not_yet_monitored for a trigger added or "
        + "changed since that run. Use this to find a thesis that appears monitored but whose falsifiers never run. "
        + "A thesis's narrativeFalsifiers are listed beside the triggers as 'model-checked, not monitored': no job "
        + "evaluates them, and they do not count toward coverage.")]
    public async Task<IReadOnlyList<ThesisEvaluabilityReport>?> ExecuteAsync(
        CancellationToken cancellationToken = default)
    {
        var effective = identity.GetUserId();
        if (effective is null)
        {
            return null;
        }

        return await handler.Handle(new GetThesisEvaluabilityQuery(effective.Value), cancellationToken);
    }
}
