namespace FinanceSentry.Modules.Alerts.Infrastructure.Jobs;

using FinanceSentry.Modules.Alerts.Application.SyncFailures;
using Hangfire;

/// <summary>
/// Files a queued sync-failure report. Outside the sync, so a slow or refusing tracker never touches it, and retried over
/// about seven hours so a short outage loses nothing. Serialized: two runs at once could both find no open issue.
/// </summary>
public sealed class SyncFailureIssueJob(SyncFailureIssueService service)
{
    [AutomaticRetry(Attempts = 5, DelaysInSeconds = [60, 300, 900, 3600, 21600])]
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public Task ExecuteAsync(SyncFailureReport report, CancellationToken ct) => service.FileAsync(report, ct);
}
