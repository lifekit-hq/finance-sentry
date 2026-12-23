namespace FinanceSentry.Core.Connections;

/// <summary>
/// Turns a sync that keeps failing into work outside the app. The connection-health recorder calls it for every attempt it
/// evaluates, so each module that reports its syncs there is covered without a change of its own; the implementation picks
/// the evaluations that count. Best-effort: a failure never reaches the sync.
/// </summary>
public interface ISyncFailureReporter
{
    Task ReportAsync(ConnectionHealthSubject subject, ConnectionHealthEvaluation evaluation, CancellationToken ct = default);
}
