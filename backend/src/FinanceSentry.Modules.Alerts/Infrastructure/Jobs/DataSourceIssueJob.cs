namespace FinanceSentry.Modules.Alerts.Infrastructure.Jobs;

using FinanceSentry.Modules.Alerts.Application.DataSourceFailures;
using FinanceSentry.Modules.Alerts.Application.SyncFailures;
using Hangfire;
using Microsoft.Extensions.Options;

/// <summary>
/// Reads every data source's health on a schedule and files the failing ones. A stale source stays stale until a refresh
/// succeeds, so the next run is the retry when GitHub refuses. Serialized: two runs at once could both find no open issue.
/// </summary>
public sealed class DataSourceIssueJob(DataSourceIssueService service, IOptionsMonitor<SyncFailureIssueOptions> options)
{
    public const string Id = "data-source-issues";

    public const string Schedule = "*/15 * * * *";

    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public Task ExecuteAsync(CancellationToken ct) =>
        options.CurrentValue.Enabled ? service.FileAsync(ct) : Task.CompletedTask;
}
