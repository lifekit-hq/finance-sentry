namespace FinanceSentry.Core.Connections;

/// <summary>
/// Keeps the daily sync record <see cref="SyncStreakCalculator"/> reads. The connection-health recorder calls
/// <see cref="RecordAsync"/> once per attempt it evaluates, so every module that reports its syncs there is counted
/// without a change of its own; it catches a failure there, so a sync never fails for its record. The data-fix and
/// reconnect members let their failure through: a reopen or reconnect that went unrecorded fails rather than leave the
/// streak counting.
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

    /// <summary>
    /// Records a manual data fix on <paramref name="subject"/> at <paramref name="at"/>: its streak ends that day
    /// (<see cref="SyncStreakRules.DataFixCode"/>).
    /// </summary>
    Task RecordDataFixAsync(ConnectionHealthSubject subject, DateTimeOffset at, CancellationToken ct = default);

    /// <summary>
    /// Records a manual data fix on the subject whose id is <paramref name="subjectId"/>, as the streak surfaces name it,
    /// for a fix made outside the app. Returns the subject, or null when the record holds no day of it.
    /// </summary>
    Task<ConnectionHealthSubject?> RecordDataFixAsync(Guid subjectId, DateTimeOffset at, CancellationToken ct = default);

    /// <summary>
    /// Records that the owner reconnected <paramref name="userId"/>'s subject <paramref name="subjectId"/> at
    /// <paramref name="at"/>: new credentials or a new consent on a connection that keeps its rows, so the streak goes on
    /// under the same id. Its streak ends that day (<see cref="SyncStreakRules.ReconnectCode"/>), except when the
    /// reconnect answers what already ended or held it (<see cref="SyncStreak.AwaitingOwner"/>,
    /// <see cref="SyncStreak.AwaitingReconsent"/>), or renews a consent the owner was warned about in the
    /// <see cref="SyncStreakRules.ReconsentWarningDays"/> before (VISION.md: a warned re-consent does not reset the count).
    /// A subject the record holds no day of has no streak to end, and nothing is written. Call it before the reconnect's
    /// first sync: a success recorded first would hide what the reconnect answered.
    /// </summary>
    /// <param name="connectionId">For an account, the connection it was reconnected from: its consent warnings count.</param>
    Task RecordReconnectAsync(
        Guid userId, Guid subjectId, Guid? connectionId, DateTimeOffset at, CancellationToken ct = default);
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
