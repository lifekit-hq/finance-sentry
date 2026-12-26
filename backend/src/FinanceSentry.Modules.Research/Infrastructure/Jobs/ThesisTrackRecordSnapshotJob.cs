namespace FinanceSentry.Modules.Research.Infrastructure.Jobs;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Repositories;
using Hangfire;
using Microsoft.Extensions.Logging;

/// <summary>
/// Weekly job (R5): (1) backfills any <see cref="ThesisEvent"/> rows still marked
/// <see cref="ThesisEvent.PricesPending"/> at their own day's closes (<see cref="EventDayPricer"/>), and (2) appends a
/// <see cref="ThesisEventType.Snapshot"/> event for every thesis with no terminal event yet, so history plots have a
/// regular cadence independent of lifecycle event density (User Story 3, Acceptance Scenario 3), then (3) stores
/// the benchmark-relative track record read off that series (fs-699), so the API and the agent read
/// persisted figures instead of recomputing them per request. Subjects are quoted under
/// <see cref="SubjectQuoteSymbols"/>, a coin under its dollar pair.
/// </summary>
public sealed class ThesisTrackRecordSnapshotJob(
    IThesisEventRepository eventRepo,
    IThesisRepository thesisRepo,
    IMarketDataService marketData,
    ICoinSymbolReader coinSymbols,
    IBenchmarkTrackRecordMaterializer trackRecord,
    ILogger<ThesisTrackRecordSnapshotJob> logger)
{
    private static readonly ThesisEventType[] TerminalEventTypes =
    [
        ThesisEventType.Closed,
        ThesisEventType.Rejected,
        ThesisEventType.Expired,
    ];

    [AutomaticRetry(Attempts = 2)]
    public async Task ExecuteAsync(CancellationToken ct = default)
    {
        await BackfillPendingAsync(ct);
        await SnapshotActiveThesesAsync(ct);
        await MaterializeRelativeTrackRecordAsync(ct);
    }

    private async Task MaterializeRelativeTrackRecordAsync(CancellationToken ct)
    {
        var userIds = await eventRepo.GetUserIdsWithEventsUnscopedAsync(ct);

        foreach (var userId in userIds)
        {
            try
            {
                await trackRecord.MaterializeAsync(userId, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(
                    ex, "ThesisTrackRecordSnapshotJob: relative track record failed for user {UserId}", userId);
            }
        }
    }

    private async Task BackfillPendingAsync(CancellationToken ct)
    {
        var pending = await eventRepo.ListPendingUnscopedAsync(ct);
        if (pending.Count == 0)
        {
            return;
        }

        var pricer = new EventDayPricer(marketData, DateOnly.FromDateTime(pending.Min(e => e.Timestamp).UtcDateTime));
        var symbolsByUser = new Dictionary<Guid, SubjectQuoteSymbols>();

        foreach (var thesisEvent in pending)
        {
            try
            {
                if (!symbolsByUser.TryGetValue(thesisEvent.UserId, out var symbols))
                {
                    symbols = await SubjectQuoteSymbols.ReadAsync(coinSymbols, thesisEvent.UserId, ct);
                    symbolsByUser[thesisEvent.UserId] = symbols;
                }

                if (await pricer.PriceAsync(thesisEvent, symbols, ct) is not { } prices)
                {
                    continue;
                }

                thesisEvent.SubjectPrice = prices.Subject;
                thesisEvent.BenchmarkPrice = prices.Benchmark;
                thesisEvent.PricesPending = false;

                await eventRepo.UpdatePricesAsync(thesisEvent, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex, "ThesisTrackRecordSnapshotJob: backfill failed for event {EventId} ({Ticker})",
                    thesisEvent.Id, LogValue.Escape(thesisEvent.Ticker));
            }
        }
    }

    private async Task SnapshotActiveThesesAsync(CancellationToken ct)
    {
        var userIds = await thesisRepo.GetUserIdsWithThesesUnscopedAsync(ct);

        foreach (var userId in userIds)
        {
            var theses = await thesisRepo.ListUnscopedAsync(userId, ct);
            var events = await eventRepo.ListUnscopedAsync(userId, subjectId: null, ct);
            var symbols = await SubjectQuoteSymbols.ReadAsync(coinSymbols, userId, ct);
            var eventsBySubject = events
                .GroupBy(e => e.SubjectId)
                .ToDictionary(g => g.Key, g => g.ToList());

            foreach (var thesis in theses)
            {
                var hasTerminalEvent = eventsBySubject.TryGetValue(thesis.Id, out var subjectEvents) &&
                    subjectEvents.Exists(e => TerminalEventTypes.Contains(e.EventType));

                if (hasTerminalEvent)
                {
                    continue;
                }

                try
                {
                    var symbol = symbols.For(thesis.Ticker);
                    var quotes = await marketData.GetQuotesAsync([symbol, ThesisEventRecorder.DefaultBenchmarkTicker], ct);

                    var hasSubject = quotes.TryGetValue(symbol, out var subjectQuote);
                    var hasBenchmark = quotes.TryGetValue(
                        ThesisEventRecorder.DefaultBenchmarkTicker, out var benchmarkQuote);

                    await eventRepo.AppendAsync(
                        new ThesisEvent
                        {
                            UserId = userId,
                            SubjectType = ThesisSubjectType.Thesis,
                            SubjectId = thesis.Id,
                            Ticker = thesis.Ticker,
                            EventType = ThesisEventType.Snapshot,
                            Timestamp = DateTimeOffset.UtcNow,
                            SubjectPrice = hasSubject ? subjectQuote!.Price : null,
                            BenchmarkPrice = hasBenchmark ? benchmarkQuote!.Price : null,
                            BenchmarkTicker = ThesisEventRecorder.DefaultBenchmarkTicker,
                            PricesPending = !(hasSubject && hasBenchmark),
                        },
                        ct);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(
                        ex, "ThesisTrackRecordSnapshotJob: snapshot failed for thesis {ThesisId} ({Ticker})",
                        thesis.Id, LogValue.Escape(thesis.Ticker));
                }
            }
        }
    }
}
