namespace FinanceSentry.Modules.Research.Application.Services;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Repositories;
using Microsoft.Extensions.Logging;

/// <summary>
/// Records price-stamped lifecycle events (R1/R2). Quote lookups go through <see cref="IMarketDataService"/>, the
/// subject under <see cref="SubjectQuoteSymbols"/> (a coin under its dollar pair); any failure (exception or missing
/// quote) still appends the event, marked <see cref="ThesisEvent.PricesPending"/> so the weekly snapshot job can
/// backfill later (FR-003) — the originating write is never blocked.
/// </summary>
public class ThesisEventRecorder(
    IThesisEventRepository repo,
    IMarketDataService marketData,
    ICoinSymbolReader coinSymbols,
    ILogger<ThesisEventRecorder> logger) : IThesisEventRecorder
{
    public const string DefaultBenchmarkTicker = "SPY";

    public Task RecordAsync(
        Guid userId,
        ThesisSubjectType subjectType,
        Guid subjectId,
        string ticker,
        ThesisEventType eventType,
        string? decisionNote = null,
        CancellationToken ct = default)
        => RecordAuditedAsync(
            userId, subjectType, subjectId, ticker, eventType, ThesisEventOrigin.User, audit: null, decisionNote, ct);

    public async Task RecordAuditedAsync(
        Guid userId,
        ThesisSubjectType subjectType,
        Guid subjectId,
        string ticker,
        ThesisEventType eventType,
        ThesisEventOrigin origin,
        ThesisAudit? audit,
        string? decisionNote = null,
        CancellationToken ct = default)
    {
        if (eventType == ThesisEventType.Created)
        {
            var existingCreated = await repo.GetLatestForSubjectUnscopedAsync(userId, subjectType, subjectId, ct);
            if (existingCreated is not null)
            {
                // Exactly one Created event per subject (data-model.md invariant) — idempotent no-op.
                return;
            }
        }

        var stamped = eventType is not (ThesisEventType.Revised or ThesisEventType.Reverted or ThesisEventType.BreakDismissed);
        var (subjectPrice, benchmarkPrice, pricesPending) = stamped
            ? await TryGetPricesAsync(userId, ticker, ct)
            : (null, null, false);

        var thesisEvent = new ThesisEvent
        {
            UserId = userId,
            SubjectType = subjectType,
            SubjectId = subjectId,
            Ticker = ticker,
            EventType = eventType,
            Timestamp = DateTimeOffset.UtcNow,
            SubjectPrice = subjectPrice,
            BenchmarkPrice = benchmarkPrice,
            BenchmarkTicker = DefaultBenchmarkTicker,
            PricesPending = pricesPending,
            DecisionNote = decisionNote,
            Origin = origin,
            Audit = audit,
        };

        await repo.AppendAsync(thesisEvent, ct);
    }

    private async Task<(decimal? SubjectPrice, decimal? BenchmarkPrice, bool PricesPending)> TryGetPricesAsync(
        Guid userId, string ticker, CancellationToken ct)
    {
        try
        {
            var symbol = (await SubjectQuoteSymbols.ReadAsync(coinSymbols, userId, ct)).For(ticker);
            var quotes = await marketData.GetQuotesAsync([symbol, DefaultBenchmarkTicker], ct);

            var hasSubject = quotes.TryGetValue(symbol, out var subjectQuote);
            var hasBenchmark = quotes.TryGetValue(DefaultBenchmarkTicker, out var benchmarkQuote);

            if (hasSubject && hasBenchmark)
            {
                return (subjectQuote!.Price, benchmarkQuote!.Price, false);
            }

            logger.LogWarning(
                "ThesisEventRecorder: quote missing for {Ticker} or {Benchmark} — recording pending",
                LogValue.Escape(symbol), DefaultBenchmarkTicker);
            return (null, null, true);
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex, "ThesisEventRecorder: quote lookup failed for {Ticker} — recording pending", LogValue.Escape(ticker));
            return (null, null, true);
        }
    }
}
