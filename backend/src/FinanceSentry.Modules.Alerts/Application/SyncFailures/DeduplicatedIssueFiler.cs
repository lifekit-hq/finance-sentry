namespace FinanceSentry.Modules.Alerts.Application.SyncFailures;

using FinanceSentry.Modules.Alerts.Domain.Ports;

/// <summary>The words of one filing: <see cref="Body"/> opens an issue, <see cref="Comment"/> is added to the open one.</summary>
public sealed record IssueText(string Title, string Body, string Comment);

/// <summary>
/// Files one moment of something that keeps failing: a new issue for its first moment, a comment on the open one after
/// that. The filer writes both hidden markers itself, so no caller can leave one out: the subject marker is how a later
/// filing finds the issue, the occurrence marker how it knows it has already written this moment. Running it twice for the
/// same moment writes once, so a retried job is safe. The text is asked for only when something will be written.
/// </summary>
public sealed class DeduplicatedIssueFiler(ISyncFailureIssueTracker tracker, SyncFailureFilings filings, TimeProvider time)
{
    public async Task FileAsync(
        string subjectMarker,
        string occurrenceMarker,
        string label,
        Func<CancellationToken, Task<IssueText>> text,
        CancellationToken ct = default)
    {
        var open = await tracker.FindOpenAsync(subjectMarker, ct);
        if (open is not null
            && (open.Body.Contains(occurrenceMarker, StringComparison.Ordinal)
                || await tracker.HasCommentAsync(open.Number, occurrenceMarker, ct)))
        {
            return;
        }

        var words = await text(ct);
        if (open is null)
        {
            // Throwing makes the job retry later, by when the issue is listed and the filing finds it.
            if (filings.MayBeUnlisted(subjectMarker, time.GetUtcNow()))
                throw new InvalidOperationException("An issue for this subject was just opened and is not listed yet; retrying later.");

            filings.Attempting(subjectMarker, time.GetUtcNow());
            await tracker.OpenAsync(words.Title, $"{subjectMarker}\n{occurrenceMarker}\n{words.Body}", label, ct);
        }
        else
        {
            await tracker.CommentAsync(open.Number, $"{occurrenceMarker}\n{words.Comment}", ct);
        }
    }
}
