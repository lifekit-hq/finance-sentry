namespace FinanceSentry.Core.Connections;

/// <summary>
/// Keeps the daily sync record <see cref="SyncStreakCalculator"/> reads. The connection-health recorder calls it once per
/// attempt it evaluates, so every module that reports its syncs there is counted without a change of its own.
/// Best-effort: an implementation never throws into the sync.
/// </summary>
public interface ISyncDayRecorder
{
    /// <param name="subject">The connection or account the attempt belongs to.</param>
    /// <param name="evaluation">The policy's verdict on the attempt.</param>
    /// <param name="failure">The failure, or null for a success.</param>
    /// <param name="countsAsSync">False for a probe, whose success is not a sync.</param>
    /// <param name="at">When the attempt ended.</param>
    Task RecordAsync(
        ConnectionHealthSubject subject,
        ConnectionHealthEvaluation evaluation,
        ProviderFailure? failure,
        bool countsAsSync,
        DateTimeOffset at,
        CancellationToken ct = default);
}

/// <summary>One roster entry's streak, as the read surfaces show it.</summary>
public sealed record SyncStreakEntry(string Provider, string Kind, Guid Id, SyncStreak Streak);

/// <summary>Reads the streaks of one person's synced subjects.</summary>
public interface ISyncStreakReader
{
    /// <summary>
    /// The streak of each of <paramref name="subjects"/>, as of <paramref name="today"/> (UTC); a subject with no record
    /// gets <see cref="SyncStreak.None"/>. Scoped by <paramref name="userId"/> itself, so a caller with no principal reads
    /// the same rows as a request.
    /// </summary>
    Task<IReadOnlyList<SyncStreakEntry>> GetAsync(
        Guid userId, IReadOnlyList<ConnectionHealthEntry> subjects, DateOnly today, CancellationToken ct = default);
}
