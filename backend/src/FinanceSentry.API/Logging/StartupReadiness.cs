namespace FinanceSentry.API.Logging;

using Microsoft.Extensions.Diagnostics.HealthChecks;

/// <summary>
/// Whether the API is still starting, as the log lines of its readiness answers see it. Readiness answers 503 at
/// first by design: the <see cref="HangfireCheck"/> check needs a registered Hangfire server, and that server starts
/// among the host's last hosted services, after the API is already listening. Starting ends for good at the first
/// Healthy readiness answer, and at the latest <see cref="Grace"/> after the host reports started, so an API that
/// never becomes ready logs its unready answers at Error again.
/// </summary>
public sealed class StartupReadiness(TimeProvider time)
{
    public const string Path = "/api/v1/health/ready";

    public const string HangfireCheck = "hangfire";

    /// <summary>
    /// Hangfire's server starts just before the host reports started and registers itself well within a second,
    /// even on a loaded host, so a minute is ample for the first ready answer.
    /// </summary>
    public static readonly TimeSpan Grace = TimeSpan.FromMinutes(1);

    private const long NotStarted = -1;

    private long _hostStartedAt = NotStarted;
    private volatile bool _wasReady;

    public bool IsStarting
    {
        get
        {
            if (_wasReady)
                return false;

            var startedAt = Interlocked.Read(ref _hostStartedAt);
            return startedAt == NotStarted || time.GetElapsedTime(startedAt) < Grace;
        }
    }

    /// <summary>Called once the host reports started (<c>IHostApplicationLifetime.ApplicationStarted</c>).</summary>
    public void HostStarted() => Interlocked.CompareExchange(ref _hostStartedAt, time.GetTimestamp(), NotStarted);

    /// <summary>Called with the overall status of every readiness answer.</summary>
    public void Answered(HealthStatus status)
    {
        if (status == HealthStatus.Healthy)
            _wasReady = true;
    }
}
