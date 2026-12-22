using System.ComponentModel;
using FinanceSentry.Mcp.Abstractions;
using FinanceSentry.Modules.Alerts.Application.Services;
using ModelContextProtocol.Server;

namespace FinanceSentry.Mcp.Tools;

[McpServerToolType]
public sealed class GetSyncStreaksTool(IIdentityResolver identity, SyncStreakService streaks, TimeProvider time)
{
    [McpServerTool(Name = "get_sync_streaks")]
    [Description("Per connected account (bank, brokerage, crypto, Inzhur): currentDays, the run of consecutive UTC days it synced " +
        "with no owner action, and longestDays, the best run so far, with lastResetReason (missed_sync; data_fix, a manual " +
        "data fix such as the owner reopening a retired account; or owner_action:<provider code>) and lastResetOn. institution " +
        "is the Accounts page row the account sits under. A periodic open-banking re-consent the owner was warned about does not reset it: those days are " +
        "not counted, and awaitingReconsent is true until a sync succeeds again (the account then does not meet the target). " +
        "allMeetTarget is true when every account has currentDays of at least targetDays (14), which is Done measure 1. " +
        "asOf is the UTC day the streaks were read for.")]
    public async Task<SyncStreaksResult> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var userId = identity.GetUserId();
        return userId is null
            ? new SyncStreaksResult(DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime), FinanceSentry.Core.Connections.SyncStreakRules.TargetDays, false, [])
            : await streaks.GetAsync(userId.Value, cancellationToken);
    }
}
