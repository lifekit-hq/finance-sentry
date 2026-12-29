namespace FinanceSentry.Modules.Alerts.Application.DataSourceFailures;

using System.Collections.Concurrent;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Alerts.Domain.Ports;

/// <summary>
/// Reports every data source that reads stale or unavailable past one failed refresh: one tracker issue per source, and an
/// occurrence added for each later moment (see <see cref="DataSourceIssueText.Occurrence"/>). A scan repeats every 15
/// minutes, so a moment already reported is not sent again; that memory is this process's, and a restart reports the
/// current moment once more. Each source reports its own health, so a new source is covered without a change here.
/// Health is held in memory, so this sees the sources of the process it runs in, and reports them as that
/// <see cref="DataSourceIssueProcess"/>.
/// </summary>
public sealed class DataSourceIssueService(
    IEnumerable<IDataSourceHealthReader> sources, ISyncFailureIssueTracker tracker, DataSourceIssueProcess process)
{
    private readonly ConcurrentDictionary<string, string> _reported = new();

    public void Report()
    {
        foreach (var source in sources)
        {
            var health = source.Read();
            if (!DataSourceIssueText.IsReportable(health))
                continue;

            var fingerprint = DataSourceIssueText.Fingerprint(health, process);
            var occurrence = DataSourceIssueText.Occurrence(health);
            if (_reported.TryGetValue(fingerprint, out var last) && last == occurrence)
                continue;

            tracker.Capture(DataSourceIssueText.Event(health, process));
            _reported[fingerprint] = occurrence;
        }
    }
}
