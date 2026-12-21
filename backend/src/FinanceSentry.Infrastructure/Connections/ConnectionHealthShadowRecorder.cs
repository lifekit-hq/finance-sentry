namespace FinanceSentry.Infrastructure.Connections;

using FinanceSentry.Core.Connections;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

/// <summary>
/// Shadow mode of the connection-health policy (Option B, S1). Runs the policy on each reported attempt,
/// stores the resulting health, and logs one structured line carrying the outcome the policy would take,
/// so a week of production can be compared with the alerts that actually fired. Changes no alert.
/// </summary>
public sealed class ConnectionHealthShadowRecorder(
    IOptionsMonitor<ConnectionHealthOptions> options,
    IOptionsMonitor<ConnectionHealthSourceOptions> sourceOptions,
    TimeProvider time,
    ILogger<ConnectionHealthShadowRecorder> logger,
    IEnumerable<ISyncDayRecorder>? syncDayRecorders = null) : IConnectionHealthShadow
{
    public Task<ConnectionHealthEvaluation?> RecordSuccessAsync(
        ConnectionHealthSubject subject,
        ConnectionHealth current,
        Func<ConnectionHealth, CancellationToken, Task> persist,
        CancellationToken ct = default) =>
        RecordAsync(subject, null, () => ConnectionHealthPolicy.RecordSuccess(current, time.GetUtcNow()), persist, ct, countsAsSync: true);

    public Task<ConnectionHealthEvaluation?> RecordProbeSuccessAsync(
        ConnectionHealthSubject subject,
        ConnectionHealth current,
        Func<ConnectionHealth, CancellationToken, Task> persist,
        CancellationToken ct = default) =>
        RecordAsync(
            subject, null, () => ConnectionHealthPolicy.RecordProbeSuccess(current, time.GetUtcNow()), persist, ct, "probe success");

    public Task<ConnectionHealthEvaluation?> RecordFailureAsync(
        ConnectionHealthSubject subject,
        ConnectionHealth current,
        ProviderFailure failure,
        Func<ConnectionHealth, CancellationToken, Task> persist,
        CancellationToken ct = default) =>
        RecordAsync(
            subject,
            failure,
            () => ConnectionHealthPolicy.RecordFailure(
                current,
                failure,
                time.GetUtcNow(),
                options.CurrentValue,
                sourceOptions.Get(subject.Provider),
                subject.ConnectedAt),
            persist,
            ct);

    public Task<ConnectionHealthEvaluation?> RecordProbeFailureAsync(
        ConnectionHealthSubject subject,
        ConnectionHealth current,
        ProviderFailure failure,
        Func<ConnectionHealth, CancellationToken, Task> persist,
        CancellationToken ct = default) =>
        RecordAsync(
            subject,
            failure,
            () => ConnectionHealthPolicy.RecordProbeFailure(
                current,
                failure,
                time.GetUtcNow(),
                options.CurrentValue,
                sourceOptions.Get(subject.Provider),
                subject.ConnectedAt),
            persist,
            ct,
            "probe failure");

    private async Task<ConnectionHealthEvaluation?> RecordAsync(
        ConnectionHealthSubject subject,
        ProviderFailure? failure,
        Func<ConnectionHealthEvaluation> evaluate,
        Func<ConnectionHealth, CancellationToken, Task> persist,
        CancellationToken ct,
        string? attempt = null,
        bool countsAsSync = false)
    {
        try
        {
            var evaluation = evaluate();

            logger.LogInformation(
                "Connection health (shadow): {Provider} {SubjectKind} {SubjectId} of user {UserId} went "
                + "{PreviousHealthState} -> {HealthState}, would {HealthOutcome}; attempt {Attempt} "
                + "{FailureClass}/{FailureStrength} {FailureCode}, {ConsecutiveFailures} consecutive failures, "
                + "not before {NotBefore:O}",
                subject.Provider,
                subject.Kind,
                subject.Id,
                subject.UserId,
                evaluation.Previous.State,
                evaluation.Health.State,
                evaluation.Outcome,
                attempt ?? (failure is null ? "success" : "failure"),
                failure?.Class,
                failure?.Strength,
                failure?.Code,
                evaluation.Health.ConsecutiveFailures,
                evaluation.Health.NotBefore);

            if (evaluation.Health != evaluation.Previous)
                await persist(evaluation.Health, ct);

            await RecordSyncDayAsync(subject, evaluation, failure, countsAsSync, ct);
            return evaluation;
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Connection health (shadow): could not record the attempt for {Provider} {SubjectKind} {SubjectId}",
                subject.Provider,
                subject.Kind,
                subject.Id);
            return null;
        }
    }

    /// <summary>
    /// Feeds the daily record behind the sync streak. Its own failure is logged and dropped: the streak is a measure, never
    /// a reason for the health record or the sync to fail.
    /// </summary>
    private async Task RecordSyncDayAsync(
        ConnectionHealthSubject subject,
        ConnectionHealthEvaluation evaluation,
        ProviderFailure? failure,
        bool countsAsSync,
        CancellationToken ct)
    {
        foreach (var recorder in syncDayRecorders ?? [])
        {
            try
            {
                await recorder.RecordAsync(subject, evaluation, failure, countsAsSync, time.GetUtcNow(), ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(
                    ex,
                    "Sync streak: could not record the day for {Provider} {SubjectKind} {SubjectId}",
                    subject.Provider,
                    subject.Kind,
                    subject.Id);
            }
        }
    }
}
