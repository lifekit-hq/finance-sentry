namespace FinanceSentry.Modules.Alerts.Application.DataSourceFailures;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Alerts.Application.SyncFailures;

/// <summary>
/// Files every data source that reads stale or unavailable past one failed refresh: one issue per source, under the same
/// token and label as a failing sync, and a comment per later moment. Each source reports its own health, so a new source
/// is covered without a change here. Health is held in memory, so this sees the sources of the process it runs in, and
/// files them as that <see cref="DataSourceIssueProcess"/>.
/// </summary>
public sealed class DataSourceIssueService(
    IEnumerable<IDataSourceHealthReader> sources, DeduplicatedIssueFiler filer, DataSourceIssueProcess process)
{
    public async Task FileAsync(CancellationToken ct = default)
    {
        foreach (var source in sources)
        {
            var health = source.Read();
            if (!DataSourceIssueText.IsReportable(health))
                continue;

            await filer.FileAsync(
                DataSourceIssueText.SubjectMarker(health, process),
                DataSourceIssueText.OccurrenceMarker(health),
                SyncFailureIssueText.Label,
                _ => Task.FromResult(DataSourceIssueText.Text(health, process)),
                ct);
        }
    }
}
