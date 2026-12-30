namespace FinanceSentry.Modules.Research.Application.Services;

using FinanceSentry.Infrastructure.Observability.Hangfire;

/// <summary>
/// Tracks consecutive-failure counts for the analyst-actions run's sources (marketbeat, finnhub) so the
/// ingestion job can alert only after two consecutive failures per source (FR-009). The counts are kept in
/// the durable streak store, because the api restarts between nightly runs: a count held in the process
/// was back to zero every night, and the alert never came due.
/// </summary>
public interface IAnalystSourceHealth
{
    /// <summary>Increment the source's failure counter and return the new consecutive-failure count.</summary>
    int RecordFailure(string source);

    /// <summary>Reset the source's failure counter after a successful run.</summary>
    void RecordSuccess(string source);
}

public sealed class AnalystSourceHealth(IJobFailureStreakStore streaks) : IAnalystSourceHealth
{
    private const string KeyPrefix = "analyst-source:";

    public int RecordFailure(string source)
    {
        var key = Key(source);
        var count = streaks.Get(key).Count + 1;
        streaks.Set(key, new JobFailureStreak(count, Alerted: false));
        return count;
    }

    public void RecordSuccess(string source)
    {
        var key = Key(source);
        if (streaks.Get(key) != JobFailureStreak.Empty)
        {
            streaks.Set(key, JobFailureStreak.Empty);
        }
    }

    // Source names compare case-insensitively, so "MarketBeat" and "marketbeat" share one streak.
    private static string Key(string source) => KeyPrefix + source.ToLowerInvariant();
}
