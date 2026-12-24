namespace FinanceSentry.Modules.Alerts.Application.DataSourceFailures;

/// <summary>
/// The process a data-source scan runs in, named as its log's <c>app</c> tag. Health is held in each process's memory, so
/// each process scans its own sources and files them under subjects no other process files: the guard against GitHub's
/// listing lag, <see cref="SyncFailures.SyncFailureFilings"/>, is in memory too and sees only its own process's filings.
/// </summary>
public sealed record DataSourceIssueProcess(string Name)
{
    /// <summary>
    /// The API. Its subjects and titles name no process: it filed data sources before any other process did, and an issue it
    /// opened then must still be found by its marker.
    /// </summary>
    public static readonly DataSourceIssueProcess Api = new("finance-sentry");
}
