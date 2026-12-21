namespace FinanceSentry.Modules.Alerts.Application.Services;

using FinanceSentry.Core.Connections;

/// <summary>One account's streak, as the API and the MCP tool return it.</summary>
public sealed record SyncStreakAccount(
    string Provider,
    string Kind,
    Guid Id,
    int CurrentDays,
    int LongestDays,
    string? LastResetReason,
    DateOnly? LastResetOn,
    DateOnly? TrackedSince,
    bool AwaitingReconsent,
    bool MeetsTarget);

/// <summary>Every connected account's streak and whether all of them reach the target (Done measure 1).</summary>
public sealed record SyncStreaksResult(int TargetDays, bool AllMeetTarget, IReadOnlyList<SyncStreakAccount> Accounts);

/// <summary>
/// The streaks of a person's connected accounts. The roster is what the sync modules report as currently connected
/// (<see cref="IConnectionHealthReader"/>), so a closed account stops counting; a connection that has accounts of its own
/// is counted through them, not twice.
/// </summary>
public sealed class SyncStreakService(
    IEnumerable<IConnectionHealthReader> healthReaders, ISyncStreakReader streaks, TimeProvider time)
{
    public async Task<SyncStreaksResult> GetAsync(Guid userId, CancellationToken ct = default)
    {
        var entries = new List<ConnectionHealthEntry>();
        foreach (var reader in healthReaders)
            entries.AddRange(await reader.GetForUserAsync(userId, ct));

        var withAccounts = entries.Where(e => e.IsAccount && e.ConnectionId is not null).Select(e => e.ConnectionId!.Value).ToHashSet();
        var roster = entries.Where(e => e.IsAccount || !withAccounts.Contains(e.Id)).ToList();

        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var read = await streaks.GetAsync(userId, roster, today, ct);
        var accounts = read
            .OrderBy(e => e.Provider, StringComparer.Ordinal).ThenBy(e => e.Id)
            .Select(e => new SyncStreakAccount(
                e.Provider, e.Kind, e.Id, e.Streak.CurrentDays, e.Streak.LongestDays, e.Streak.LastResetReason,
                e.Streak.LastResetOn, e.Streak.TrackedSince, e.Streak.AwaitingReconsent,
                e.Streak.MeetsTarget))
            .ToList();

        return new SyncStreaksResult(SyncStreakRules.TargetDays, accounts.Count > 0 && accounts.All(a => a.MeetsTarget), accounts);
    }
}
