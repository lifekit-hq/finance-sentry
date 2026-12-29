namespace FinanceSentry.Modules.Alerts.Application.SyncFailures;

using FinanceSentry.Core.Connections;
using FinanceSentry.Modules.Alerts.Domain.Ports;

/// <summary>Reports one sync failure to the tracker: one issue per account and failure class, an occurrence added for each later moment.</summary>
public sealed class SyncFailureIssueService(ISyncFailureIssueTracker tracker, ISyncStreakReader streaks, TimeProvider time)
{
    public async Task FileAsync(SyncFailureReport report, CancellationToken ct = default)
    {
        var streak = await ReadStreakAsync(report, ct);
        tracker.Capture(SyncFailureIssueText.Event(report, streak));
    }

    private async Task<SyncStreak> ReadStreakAsync(SyncFailureReport report, CancellationToken ct)
    {
        var subject = new ConnectionHealthEntry(report.Provider, report.Kind, report.SubjectId, new ConnectionHealth(), IsAccount: false);
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var read = await streaks.GetAsync(report.UserId, [subject], today, ct);
        return read[0].Streak;
    }
}
