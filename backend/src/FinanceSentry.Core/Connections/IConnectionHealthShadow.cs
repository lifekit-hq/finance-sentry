namespace FinanceSentry.Core.Connections;

/// <summary>
/// Shadow mode of the connection-health policy (Option B, slice S1): a sync path reports each attempt here,
/// the policy's verdict is logged and the new health stored through <c>persist</c>. Recording also feeds the
/// daily sync record (<see cref="ISyncDayRecorder"/>) and, when the policy judges the sync failing, the issue
/// reporter (<see cref="ISyncFailureReporter"/>); neither changes an alert. A provider in
/// <see cref="ConnectionHealthOptions.ActiveProviders"/> raises and resolves its alert from the returned
/// evaluation; every other provider ignores it and keeps its own alerting.
/// Best-effort: a failure here is logged and swallowed, never thrown into the sync.
/// </summary>
public interface IConnectionHealthShadow
{
    /// <returns>The evaluation, or null if it could not be recorded.</returns>
    Task<ConnectionHealthEvaluation?> RecordSuccessAsync(
        ConnectionHealthSubject subject,
        ConnectionHealth current,
        Func<ConnectionHealth, CancellationToken, Task> persist,
        CancellationToken ct = default);

    /// <returns>The evaluation, or null if it could not be recorded.</returns>
    Task<ConnectionHealthEvaluation?> RecordFailureAsync(
        ConnectionHealthSubject subject,
        ConnectionHealth current,
        ProviderFailure failure,
        Func<ConnectionHealth, CancellationToken, Task> persist,
        CancellationToken ct = default);

    /// <summary>
    /// A successful probe (<see cref="IConnectionHealthProbe"/>): as <see cref="RecordSuccessAsync"/>, through
    /// <see cref="ConnectionHealthPolicy.RecordProbeSuccess"/>, so a probe clears a suspicion but never heals a Dormant
    /// connection.
    /// </summary>
    /// <returns>The evaluation, or null if it could not be recorded.</returns>
    Task<ConnectionHealthEvaluation?> RecordProbeSuccessAsync(
        ConnectionHealthSubject subject,
        ConnectionHealth current,
        Func<ConnectionHealth, CancellationToken, Task> persist,
        CancellationToken ct = default);

    /// <summary>
    /// A failed probe (<see cref="IConnectionHealthProbe"/>): as <see cref="RecordFailureAsync"/>, through
    /// <see cref="ConnectionHealthPolicy.RecordProbeFailure"/>, so a credential failure confirms a standing suspicion.
    /// </summary>
    /// <returns>The evaluation, or null if it could not be recorded.</returns>
    Task<ConnectionHealthEvaluation?> RecordProbeFailureAsync(
        ConnectionHealthSubject subject,
        ConnectionHealth current,
        ProviderFailure failure,
        Func<ConnectionHealth, CancellationToken, Task> persist,
        CancellationToken ct = default);
}

/// <summary>Which connection an attempt belongs to, for the log line.</summary>
/// <param name="Provider">The provider, as the sync path names it (<c>monobank</c>, <c>ibkr</c>, …).</param>
/// <param name="Kind">The row that carries the health (<c>BankAccount</c>, <c>IBKRCredential</c>, …).</param>
/// <param name="Id">That row's id.</param>
/// <param name="UserId">Its owner.</param>
/// <param name="ConnectedAt">When the connection was made, where the row records it; null where it does not.</param>
/// <param name="ConnectionId">For an account, the connection it syncs through; null for a connection itself.</param>
/// <param name="MirrorsConnection">
/// An account's copy of a failure that is also charged to its connection, so one broken sign-in is reported once, by the
/// connection, and not once per account.
/// </param>
public sealed record ConnectionHealthSubject(
    string Provider, string Kind, Guid Id, Guid UserId, DateTimeOffset? ConnectedAt = null, Guid? ConnectionId = null,
    bool MirrorsConnection = false);
