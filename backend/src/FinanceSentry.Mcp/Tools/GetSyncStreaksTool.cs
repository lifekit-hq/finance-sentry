using System.ComponentModel;
using FinanceSentry.Mcp.Abstractions;
using FinanceSentry.Modules.Alerts.Application.Services;
using ModelContextProtocol.Server;

namespace FinanceSentry.Mcp.Tools;

[McpServerToolType]
public sealed class GetSyncStreaksTool(IIdentityResolver identity, SyncStreakService streaks)
{
    [McpServerTool(Name = "get_sync_streaks")]
    [Description("Per connected account (bank, brokerage, crypto, Inzhur): currentDays, the run of consecutive UTC days it synced " +
        "with no owner action, and longestDays, the best run so far, with lastResetReason (missed_sync, or owner_action:<provider " +
        "code>) and lastResetOn. A periodic open-banking re-consent the owner was warned about does not reset it: those days are " +
        "not counted, and awaitingReconsent is true until a sync succeeds again (the account then does not meet the target). " +
        "allMeetTarget is true when every account has currentDays of at least targetDays (14), which is Done measure 1.")]
    public async Task<SyncStreaksResult> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var userId = identity.GetUserId();
        return userId is null ? new SyncStreaksResult(FinanceSentry.Core.Connections.SyncStreakRules.TargetDays, false, [])
            : await streaks.GetAsync(userId.Value, cancellationToken);
    }
}
