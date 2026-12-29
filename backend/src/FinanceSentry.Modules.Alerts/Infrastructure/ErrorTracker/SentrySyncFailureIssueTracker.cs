namespace FinanceSentry.Modules.Alerts.Infrastructure.ErrorTracker;

using FinanceSentry.Modules.Alerts.Domain.Ports;
using Sentry;

/// <summary>
/// Reports through the host's Sentry SDK (started by <c>ErrorTracker.AddErrorReporting</c>), so the scrubber, release and
/// environment of every other error apply. The fingerprint replaces the SDK's grouping by stack: the first event of a
/// fingerprint opens an issue and each later one adds an occurrence to it. The event carries no exception, so the tracker
/// has nothing but the fields passed in.
/// </summary>
public sealed class SentrySyncFailureIssueTracker(IHub hub) : ISyncFailureIssueTracker
{
    public bool IsEnabled => hub.IsEnabled;

    public void Capture(TrackerEvent trackerEvent)
    {
        var evt = new SentryEvent
        {
            Message = new SentryMessage { Message = trackerEvent.Title },
            Level = SentryLevel.Error,
            Logger = "sync-failure",
        };
        evt.SetFingerprint([trackerEvent.Fingerprint]);
        foreach (var (key, value) in trackerEvent.Tags)
            evt.SetTag(key, value);
        foreach (var (key, value) in trackerEvent.Facts)
            evt.SetExtra(key, value);
        hub.CaptureEvent(evt);
    }
}
