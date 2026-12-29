namespace FinanceSentry.Tests.Unit.Alerts;

using FinanceSentry.Modules.Alerts.Domain.Ports;

/// <summary>
/// The error tracker's grouping as the tests need it, held in memory: events with one fingerprint are one issue, and each
/// event after the first is an occurrence added to it, as in Bugsink. The real SDK path is pinned in
/// <see cref="SentrySyncFailureIssueTrackerTests"/>.
/// </summary>
internal sealed class RecordingTracker : ISyncFailureIssueTracker
{
    public bool IsEnabled { get; set; } = true;

    private readonly object _gate = new();
    private readonly List<TrackerEvent> _events = [];
    private TaskCompletionSource _captured = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public IReadOnlyList<TrackerEvent> Events
    {
        get
        {
            lock (_gate)
                return _events.ToList();
        }
    }

    public IReadOnlyList<TrackerIssue> Issues =>
        Events.GroupBy(e => e.Fingerprint).Select(g => new TrackerIssue(g.First().Title, g.ToList())).ToList();

    public void Capture(TrackerEvent trackerEvent)
    {
        lock (_gate)
        {
            _events.Add(trackerEvent);
            _captured.TrySetResult();
            _captured = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    /// <summary>Waits until <paramref name="count"/> events have arrived, for work the test does not call itself, such as a scan on a timer. Fails after 30 seconds.</summary>
    public async Task WaitForEventsAsync(int count)
    {
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            Task next;
            lock (_gate)
            {
                if (_events.Count >= count)
                    return;
                next = _captured.Task;
            }
            await next.WaitAsync(bound.Token);
        }
    }

    internal sealed record TrackerIssue(string Title, IReadOnlyList<TrackerEvent> Occurrences);
}
