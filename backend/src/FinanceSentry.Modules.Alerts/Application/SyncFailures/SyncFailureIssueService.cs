namespace FinanceSentry.Modules.Alerts.Application.SyncFailures;

using FinanceSentry.Core.Connections;
using FinanceSentry.Modules.Alerts.Domain.Ports;

/// <summary>
/// Files one report: a new issue for the first failure of a subject and failure class, a comment on the open one after
/// that. Running it twice for the same moment writes once, so a retried job is safe.
/// </summary>
public sealed class SyncFailureIssueService(
    ISyncFailureIssueTracker tracker, ISyncStreakReader streaks, TimeProvider time)
{
    public async Task FileAsync(SyncFailureReport report, CancellationToken ct = default)
    {
        var open = await tracker.FindOpenAsync(SyncFailureIssueText.SubjectMarker(report), ct);
        var occurrence = SyncFailureIssueText.OccurrenceMarker(report);
        if (open is not null
            && (open.Body.Contains(occurrence, StringComparison.Ordinal)
                || await tracker.HasCommentAsync(open.Number, occurrence, ct)))
        {
            return;
        }

        var streak = await ReadStreakAsync(report, ct);
        if (open is null)
        {
            await tracker.OpenAsync(
                SyncFailureIssueText.Title(report), SyncFailureIssueText.Body(report, streak), SyncFailureIssueText.Label, ct);
        }
        else
        {
            await tracker.CommentAsync(open.Number, SyncFailureIssueText.Comment(report, streak), ct);
        }
    }

    private async Task<SyncStreak> ReadStreakAsync(SyncFailureReport report, CancellationToken ct)
    {
        var subject = new ConnectionHealthEntry(report.Provider, report.Kind, report.SubjectId, new ConnectionHealth(), IsAccount: false);
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var read = await streaks.GetAsync(report.UserId, [subject], today, ct);
        return read[0].Streak;
    }
}
