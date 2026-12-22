namespace FinanceSentry.Modules.Alerts.Application.SyncFailures;

using System.Collections.Concurrent;

/// <summary>
/// The issues this process has just tried to open, by subject marker. GitHub's list of open issues does not show a new
/// issue for several seconds (seen on the real API: a repeat two seconds after the first opened a second issue), so a
/// listing miss inside this window is not proof that no issue exists. It lives in memory: the API runs as one process, and
/// after a restart the window has usually passed.
/// </summary>
public sealed class SyncFailureFilings
{
    public static readonly TimeSpan ListingLag = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _attempted = new();

    public void Attempting(string subjectMarker, DateTimeOffset now) => _attempted[subjectMarker] = now;

    public bool MayBeUnlisted(string subjectMarker, DateTimeOffset now) =>
        _attempted.TryGetValue(subjectMarker, out var at) && now - at < ListingLag;
}
