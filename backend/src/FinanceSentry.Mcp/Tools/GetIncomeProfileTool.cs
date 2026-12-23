using System.ComponentModel;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Mcp.Abstractions;
using FinanceSentry.Mcp.Auditing;
using FinanceSentry.Modules.Wealth.Application.Queries;
using ModelContextProtocol.Server;

namespace FinanceSentry.Mcp.Tools;

[McpServerToolType]
public sealed class GetIncomeProfileTool(
    IQueryHandler<GetIncomeProfileQuery, IncomeProfileResponse> profileHandler,
    IIdentityResolver identity)
{
    private readonly IQueryHandler<GetIncomeProfileQuery, IncomeProfileResponse> _profileHandler = profileHandler;
    private readonly IIdentityResolver _identity = identity;

    // Every call is put on the audit trail before it runs, by the field names the tool can disclose.
    [SensitiveProfile("Amount")]
    [McpServerTool(Name = "get_income_profile")]
    [Description("Returns observedMonthlyUsd, the cashflow profile's median month of income in USD (null with observedReason when fewer than three complete months exist). Reading this is recorded on the person's audit trail (tool name, field names, who asked - never values). Context for the person's own planning, never advice or a trading signal.")]
    public async Task<IncomeProfileResponse?> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var effective = _identity.GetUserId();
        if (effective is null) return null;
        var userIdVal = effective.Value;

        return await _profileHandler.Handle(new GetIncomeProfileQuery(userIdVal), cancellationToken);
    }
}
