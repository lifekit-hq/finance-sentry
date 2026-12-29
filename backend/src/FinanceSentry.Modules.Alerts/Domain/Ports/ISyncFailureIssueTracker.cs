namespace FinanceSentry.Modules.Alerts.Domain.Ports;

/// <summary>
/// One failing sync or data source as the tracker holds it. Every field is the app's own constant, a count or a code
/// that passed the long-number guard: the tracker is shared, so nothing here may carry an account number or error text.
/// </summary>
/// <param name="Fingerprint">The dedupe key: events with the same one are one issue in the tracker, and each later event adds to it.</param>
/// <param name="Title">The issue's headline.</param>
/// <param name="Tags">Searchable facts such as provider, account kind and error class.</param>
/// <param name="Facts">Counts and states shown on the issue, such as the sync-health streak.</param>
public sealed record TrackerEvent(
    string Fingerprint,
    string Title,
    IReadOnlyDictionary<string, string> Tags,
    IReadOnlyDictionary<string, string> Facts);

/// <summary>The error tracker a failing sync or data source is reported to. It sends nothing while the tracker is off.</summary>
public interface ISyncFailureIssueTracker
{
    /// <summary>True when events reach a tracker, false when no tracker is configured.</summary>
    bool IsEnabled { get; }

    void Capture(TrackerEvent trackerEvent);
}
