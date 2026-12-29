namespace FinanceSentry.Modules.Alerts.Application.DataSourceFailures;

using System.Globalization;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Alerts.Domain.Ports;

/// <summary>
/// When a data source's health is reported to the tracker, and its fields: the source's name, its state and the process
/// that read it (the app's own constants) and a count. The reader's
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

    public static string Fingerprint(DataSourceHealth health, DataSourceIssueProcess process) =>
        process == DataSourceIssueProcess.Api
            ? $"data-source-failure:{health.Source}"
            : $"data-source-failure:{health.Source}@{process.Name}";

    // The last success names the failing stretch, so the same stretch turning from stale to unavailable is a new moment, and so
    // is a new stretch after a recovery. Health is held in memory: a stretch that outlives a restart reads "never" afterwards.
    public static string Occurrence(DataSourceHealth health) =>
        $"{health.State}:{health.LastSuccessAt?.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) ?? "never"}";

    public static TrackerEvent Event(DataSourceHealth health, DataSourceIssueProcess process) => new(
        Fingerprint(health, process),
        process == DataSourceIssueProcess.Api
            ? $"Data source failing: {health.Source}"
            : $"Data source failing: {health.Source} in {process.Name}",
        new Dictionary<string, string>
        {
            ["source"] = health.Source,
            ["process"] = process.Name,
            ["health_state"] = health.State.ToString(),
        },
        new Dictionary<string, string>
        {
            ["failed_refreshes_in_a_row"] = health.ConsecutiveFailures.ToString(CultureInfo.InvariantCulture),
            ["last_success_known"] = (health.LastSuccessAt is not null).ToString(CultureInfo.InvariantCulture),
        });
}
