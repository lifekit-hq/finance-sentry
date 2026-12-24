namespace FinanceSentry.Modules.Alerts.Application.DataSourceFailures;

using System.Globalization;
using System.Text;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Alerts.Application.SyncFailures;

/// <summary>
/// When a data source's health is filed as an issue, and its words. The issue can be public, so it holds the source's name,
/// its state and the process that read it (the app's own constants), a count and dates. The reader's
/// <see cref="DataSourceHealth.Detail"/> is never written: it carries the exception message, which can name a proxy, an
/// internal address or a provider's own words.
/// </summary>
public static class DataSourceIssueText
{
    // One failed refresh is never reported, as one failed sync request is not: the next refresh failing too confirms it.
    // A refresh already retries within itself before it counts as failed.
    public const int ConfirmedAfter = 2;

    public static bool IsReportable(DataSourceHealth health) =>
        health.State is DataSourceHealthState.Stale or DataSourceHealthState.Unavailable
        && health.ConsecutiveFailures >= ConfirmedAfter;

    public static string SubjectMarker(DataSourceHealth health, DataSourceIssueProcess process) =>
        process == DataSourceIssueProcess.Api
            ? $"<!-- data-source-failure:{health.Source} -->"
            : $"<!-- data-source-failure:{health.Source}@{process.Name} -->";

    // The last success names the failing stretch, so the same stretch turning from stale to unavailable is a new moment, and so
    // is a new stretch after a recovery. Health is held in memory: a stretch that outlives a restart reads "never" afterwards.
    public static string OccurrenceMarker(DataSourceHealth health) =>
        $"<!-- data-source-failure-occurrence:{health.State}:{health.LastSuccessAt?.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) ?? "never"} -->";

    public static IssueText Text(DataSourceHealth health, DataSourceIssueProcess process) => new(
        process == DataSourceIssueProcess.Api
            ? $"Data source failing: {health.Source}"
            : $"Data source failing: {health.Source} in {process.Name}",
        $"A data source keeps failing to refresh.\n\n{Facts(health, process)}",
        $"The same data source is failing.\n\n{Facts(health, process)}");

    private static string Facts(DataSourceHealth health, DataSourceIssueProcess process)
    {
        var state = health.State == DataSourceHealthState.Stale
            ? "stale: an older copy is still served"
            : "unavailable: nothing usable is served, so every read that needs it fails";
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"- Source: `{health.Source}`");
        text.AppendLine(CultureInfo.InvariantCulture, $"- Process: `{process.Name}`");
        text.AppendLine(CultureInfo.InvariantCulture, $"- State: {state}");
        text.AppendLine(CultureInfo.InvariantCulture, $"- Failed refreshes in a row: {health.ConsecutiveFailures}");
        text.AppendLine(CultureInfo.InvariantCulture, $"- Last success: {Time(health.LastSuccessAt, "none since the app started")}");
        text.AppendLine(CultureInfo.InvariantCulture, $"- Last failure: {Time(health.LastFailureAt, "none recorded")}");
        text.Append("- Error: kept out of this issue; this process's error log has it at the last failure");
        return text.ToString();
    }

    private static string Time(DateTimeOffset? at, string none) =>
        at?.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture) ?? none;
}
