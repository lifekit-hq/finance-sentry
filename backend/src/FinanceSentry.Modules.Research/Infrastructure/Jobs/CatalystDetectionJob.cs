namespace FinanceSentry.Modules.Research.Infrastructure.Jobs;

using FinanceSentry.Modules.Research.Application.Services.Catalyst;
using Hangfire;
using Microsoft.Extensions.Logging;

/// <summary>
/// Daily catalyst scan (discovery funnel stage 7): 8-K items 1.01, 2.02, 5.02 and 8.01 filed on reference-universe names, so a
/// name outside coverage can enter on a filing. Runs after the 00:00 opportunity scan and before the 01:10 coverage evaluation that
/// reads the candidates it nominates. Deterministic, no model call. A feed that cannot be read at all (full-text search and the
/// submissions fallback both down) or a user it could not handle makes the job end Failed, never green-and-stale.
/// </summary>
public sealed class CatalystDetectionJob(CatalystDetector detector)
{
    public const string RecurringJobId = "catalyst-detection";

    [AutomaticRetry(Attempts = 1)]
    public async Task ExecuteAsync(CancellationToken ct = default) => await detector.RunAsync(ct);
}

/// <summary>
/// Daily GDELT attention refresh (discovery funnel stage 7): article volume per theme phrase, stored as the attention measure the
/// scorecard and readers expose. A phrase GDELT will not answer makes the attempt fail after the others are stored; any
/// failure is logged here with the job name, the step and the exception: at Warning when GDELT not answering was the only failure
/// (the provider's soft failure, kept out of the error tracker), at Error when one of this app's own steps failed. GDELT answers
/// only a minority of this host's requests, so the job is retried <see cref="RetryAttempts"/> times with Hangfire's growing delay,
/// and each retry asks only the phrases not yet measured that day. The job ends Failed only when a phrase is still unread after the
/// last retry, which the job-failure streak alert counts.
/// </summary>
public sealed class ThemeAttentionRefreshJob(ThemeAttentionRefresher refresher, ILogger<ThemeAttentionRefreshJob> logger)
{
    public const string RecurringJobId = "theme-attention-refresh";

    public const int RetryAttempts = 10;

    // LogEvents off: Hangfire logs the last failed attempt at Error itself, which would report a phrase GDELT still refused after
    // the last retry to the error tracker. Every attempt's failure is logged below instead, at the level its cause deserves.
    [AutomaticRetry(Attempts = RetryAttempts, LogEvents = false)]
    public async Task ExecuteAsync(CancellationToken ct = default)
    {
        try
        {
            var summary = await refresher.RefreshAsync(ct);
            logger.LogInformation(
                "Job {Job} finished: ran {Ran}, {Phrases} phrase(s). {Note}",
                nameof(ThemeAttentionRefreshJob), summary.Ran, summary.Phrases, summary.Note);
        }
        catch (ThemeAttentionRefreshException ex) when (ex.OnlyFeedFailures)
        {
            logger.LogWarning(ex, "Job {Job} failed at step {Step}: {Error}", nameof(ThemeAttentionRefreshJob), ex.Step, ex.Message);
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var step = ex is ThemeAttentionRefreshException refresh ? refresh.Step : "unknown";
            logger.LogError(ex, "Job {Job} failed at step {Step}: {Error}", nameof(ThemeAttentionRefreshJob), step, ex.Message);
            throw;
        }
    }
}
