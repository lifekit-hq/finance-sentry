namespace FinanceSentry.Modules.Alerts.Application.Services;

using FinanceSentry.Core.Connections;

/// <summary>One account's streak, as the API and the MCP tool return it.</summary>
/// <param name="Institution">
/// The institution the Accounts page shows the subject under (<see cref="ConnectionHealthSurface.InstitutionOf"/>: an IBKR
/// Flex feed under <c>ibkr</c>), so a reader matches a connection's streak to its row without its own provider map.
/// </param>
public sealed record SyncStreakAccount(
    string Provider,
    string Institution,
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
/// <param name="AsOf">The UTC day the streaks were read for: a streak counts days up to and including it.</param>
public sealed record SyncStreaksResult(DateOnly AsOf, int TargetDays, bool AllMeetTarget, IReadOnlyList<SyncStreakAccount> Accounts);

/// <summary>
/// The streaks of a person's connected accounts. The roster is what the sync modules report as currently connected
/// (<see cref="IConnectionHealthReader"/>), so a closed or removed account stops counting; a provider that reports accounts
/// (a bank) is counted through them, never through its connections, which outlive a relink with no accounts left.
/// </summary>
public sealed class SyncStreakService(
    IEnumerable<IConnectionHealthReader> healthReaders, ISyncStreakReader streaks, TimeProvider time)
{
    public async Task<SyncStreaksResult> GetAsync(Guid userId, CancellationToken ct = default)
    {
        var entries = new List<ConnectionHealthEntry>();
        foreach (var reader in healthReaders)
            entries.AddRange(await reader.GetForUserAsync(userId, ct));

        var providersWithAccounts = entries.Where(e => e.IsAccount).Select(e => e.Provider).ToHashSet(StringComparer.Ordinal);
        var roster = entries
            .Where(e => e.IsAccount ? !e.Retired : !providersWithAccounts.Contains(e.Provider))
            .ToList();

        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var read = await streaks.GetAsync(userId, roster, today, ct);
        var accounts = read
            .OrderBy(e => e.Provider, StringComparer.Ordinal).ThenBy(e => e.Id)
            .Select(e => new SyncStreakAccount(
                e.Provider, ConnectionHealthSurface.InstitutionOf(e.Provider), e.Kind, e.Id, e.Streak.CurrentDays, e.Streak.LongestDays, e.Streak.LastResetReason,
                e.Streak.LastResetOn, e.Streak.TrackedSince, e.Streak.AwaitingReconsent,
                e.Streak.MeetsTarget))
            .ToList();

        return new SyncStreaksResult(today, SyncStreakRules.TargetDays, accounts.Count > 0 && accounts.All(a => a.MeetsTarget), accounts);
    }
}
