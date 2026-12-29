namespace FinanceSentry.Modules.Alerts.Infrastructure.Jobs;

using FinanceSentry.Modules.Alerts.Application.SyncFailures;
using Hangfire;

/// <summary>
/// Reports a queued sync failure to the tracker. Outside the sync, so reading the streak never slows it, and retried over
/// about seven hours so a short database outage loses nothing.
/// </summary>
public sealed class SyncFailureIssueJob(SyncFailureIssueService service)
{
    [AutomaticRetry(Attempts = 5, DelaysInSeconds = [60, 300, 900, 3600, 21600])]
    public Task ExecuteAsync(SyncFailureReport report, CancellationToken ct) => service.FileAsync(report, ct);
}
