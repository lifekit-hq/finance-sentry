namespace FinanceSentry.Modules.Alerts.Application.DataSourceFailures;

/// <summary>
/// The process a data-source scan runs in, named as its log's <c>app</c> tag. Health is held in each process's memory, so
/// each process scans its own sources and reports them under fingerprints no other process uses.
/// </summary>
public sealed record DataSourceIssueProcess(string Name)
{
    /// <summary>The API. Its fingerprints and titles name no process, as the issues it opened before any other process did.</summary>
    public static readonly DataSourceIssueProcess Api = new("finance-sentry");
}
