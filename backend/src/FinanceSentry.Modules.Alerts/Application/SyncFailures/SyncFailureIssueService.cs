namespace FinanceSentry.Modules.Alerts.Application.SyncFailures;

using FinanceSentry.Core.Connections;

/// <summary>Files one sync-failure report: one issue per subject and failure class, a comment per later moment.</summary>
public sealed class SyncFailureIssueService(DeduplicatedIssueFiler filer, ISyncStreakReader streaks, TimeProvider time)
{
    public Task FileAsync(SyncFailureReport report, CancellationToken ct = default) =>
        filer.FileAsync(
            SyncFailureIssueText.SubjectMarker(report),
            SyncFailureIssueText.OccurrenceMarker(report),
            SyncFailureIssueText.Label,
            async c =>
            {
                var streak = await ReadStreakAsync(report, c);
                return new IssueText(
                    SyncFailureIssueText.Title(report),
                    SyncFailureIssueText.Body(report, streak),
                    SyncFailureIssueText.Comment(report, streak));
            },
            ct);

    private async Task<SyncStreak> ReadStreakAsync(SyncFailureReport report, CancellationToken ct)
    {
        var subject = new ConnectionHealthEntry(report.Provider, report.Kind, report.SubjectId, new ConnectionHealth(), IsAccount: false);
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var read = await streaks.GetAsync(report.UserId, [subject], today, ct);
        return read[0].Streak;
    }
}
