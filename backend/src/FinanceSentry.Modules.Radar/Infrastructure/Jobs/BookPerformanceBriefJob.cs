namespace FinanceSentry.Modules.Radar.Infrastructure.Jobs;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Radar.Application.Services;
using FinanceSentry.Modules.Radar.Domain;
using FinanceSentry.Modules.Radar.Domain.Ports;
using FinanceSentry.Modules.Radar.Domain.Repositories;
using Hangfire;
using FinanceSentry.Infrastructure.Links;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;

/// <summary>
/// Weekly cron (Monday 08:00 UTC, feature 414) that composes a verdict-first brief of book vs SPY
/// for every active user and stores a PerformanceBrief alert. The Companion dispatch pipeline picks
/// up the alert and delivers it to Telegram via list_active_alerts.
/// </summary>
[DisableConcurrentExecution(timeoutInSeconds: 300)]
public sealed class BookPerformanceBriefJob(
    IBankingTotalsReader bankingTotals,
    IBookPerformanceService performance,
    IRadarSignalRepository signals,
    ITrackRecordSource trackRecord,
    ILedgerScoreboardSource ledgerScoreboard,
    IAlertGeneratorService alerts,
    IOptions<CompanionLinksOptions> companionLinks,
    ILogger<BookPerformanceBriefJob> logger)
{
    private static readonly IReadOnlyList<BookPerformancePeriod> DefaultPeriods =
    [
        BookPerformancePeriod.OneWeek,
        BookPerformancePeriod.OneMonth,
        BookPerformancePeriod.ThreeMonths,
        BookPerformancePeriod.OneYear,
        BookPerformancePeriod.SinceInception,
    ];

    private static readonly TimeSpan SignalLookback = TimeSpan.FromDays(30);

    /// <summary>Public origin the brief's bullets link onto (<c>Companion:PublicBaseUrl</c>); empty = no links.</summary>
    private string? AppBaseUrl => companionLinks.Value.PublicBaseUrl;

    [AutomaticRetry(Attempts = 1)]
    public async Task ExecuteAsync(CancellationToken ct = default)
    {
        var userIds = await bankingTotals.GetActiveUserIdsAsync(ct);
        var failures = new List<Exception>();

        foreach (var userId in userIds)
        {
            var error = await RunForUserAsync(userId, ct);
            if (error is not null)
            {
                failures.Add(error);
            }
        }

        // One user's brief failing must not cost the others theirs, but a run where every user failed
        // produced nothing at all — surface it as a job failure so ConsecutiveFailureGaugeFilter can
        // see the streak (US2). Swallowing here made total outage indistinguishable from a
        // quiet week, which is the exact gap the filter exists to close.
        if (failures.Count > 0 && failures.Count == userIds.Count)
        {
            throw new AggregateException(
                $"Performance brief failed for all {failures.Count} active user(s).", failures);
        }
    }

    private async Task<Exception?> RunForUserAsync(Guid userId, CancellationToken ct)
    {
        try
        {
            var result = await performance.GetAsync(userId, DefaultPeriods, ct);
            if (result.Periods.Count == 0)
            {
                return null;
            }

            // Every Notable portfolio signal, not just drift: the suggested action also weighs the
            // cash floor and the position cap, and the composer partitions by signal type. The job has
            // no person in scope, so it reads the user's signals unscoped.
            var portfolioSignals = await signals.ListForUserUnscopedAsync(
                userId,
                new SignalFilter(
                    Since: DateTimeOffset.UtcNow - SignalLookback,
                    Scanner: RadarScanners.Portfolio,
                    Severity: nameof(SignalSeverity.Notable)),
                ct);

            var delta = await trackRecord.GetDeltaAsync(userId, ct);
            var ledger = await ledgerScoreboard.GetAsync(userId, ct);

            var brief = PerformanceBriefComposer.Compose(result, portfolioSignals, delta, AppBaseUrl, ledger);
            await alerts.GeneratePerformanceBriefAlertAsync(userId, brief.Headline, brief.Body, ct);
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Performance brief failed for user {UserId}", userId);
            return ex;
        }
    }
}
