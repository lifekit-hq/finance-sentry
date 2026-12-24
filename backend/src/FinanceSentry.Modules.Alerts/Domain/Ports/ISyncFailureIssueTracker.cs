namespace FinanceSentry.Modules.Alerts.Domain.Ports;

/// <summary>An open issue the app filed earlier.</summary>
public sealed record TrackedIssue(int Number, string Body);

/// <summary>The issue tracker a failing sync or data source is filed in. Every method throws when the tracker refuses or is unreachable.</summary>
public interface ISyncFailureIssueTracker
{
    /// <summary>
    /// The open issue the app's own account filed whose body holds <paramref name="marker"/>, or null. Issues anyone else
    /// opened are ignored, so a stranger cannot silence a report by copying its marker.
    /// </summary>
    Task<TrackedIssue?> FindOpenAsync(string marker, CancellationToken ct = default);

    Task OpenAsync(string title, string body, string label, CancellationToken ct = default);

    Task<bool> HasCommentAsync(int number, string marker, CancellationToken ct = default);

    Task CommentAsync(int number, string body, CancellationToken ct = default);
}
