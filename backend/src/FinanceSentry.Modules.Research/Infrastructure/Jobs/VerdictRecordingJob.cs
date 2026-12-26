namespace FinanceSentry.Modules.Research.Infrastructure.Jobs;

using FinanceSentry.Modules.Research.Application.Services;
using Hangfire;

/// <summary>
/// Daily record of the verdict word for every held and watchlist share (one row per share per day). Deterministic, no model
/// call. A share it could not read makes the job end Failed after the others are saved, never green-and-partial.
/// </summary>
public sealed class VerdictRecordingJob(VerdictDayRecorder recorder, TimeProvider clock)
{
    public const string RecurringJobId = "verdict-recording";

    [AutomaticRetry(Attempts = 1)]
    public async Task ExecuteAsync(CancellationToken ct = default)
        => await recorder.RecordAllAsync(clock.GetUtcNow(), ct);
}
