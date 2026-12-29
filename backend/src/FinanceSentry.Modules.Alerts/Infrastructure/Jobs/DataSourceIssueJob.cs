namespace FinanceSentry.Modules.Alerts.Infrastructure.Jobs;

using FinanceSentry.Modules.Alerts.Application.DataSourceFailures;
using FinanceSentry.Modules.Alerts.Domain.Ports;
using Hangfire;

/// <summary>
/// Reads every data source's health on a schedule and reports the failing ones to the tracker. A stale source stays stale
/// until a refresh succeeds, so the next run reports a moment the last one missed. Serialized: the service remembers the
/// moments it reported, and two runs at once could both report one.
/// </summary>
public sealed class DataSourceIssueJob(DataSourceIssueService service, ISyncFailureIssueTracker tracker)
{
    public const string Id = "data-source-issues";

    public const string Schedule = "*/15 * * * *";

    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public Task ExecuteAsync(CancellationToken ct)
    {
        if (tracker.IsEnabled)
            service.Report();
        return Task.CompletedTask;
    }
}
