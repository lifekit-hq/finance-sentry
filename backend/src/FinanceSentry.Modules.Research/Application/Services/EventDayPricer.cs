namespace FinanceSentry.Modules.Research.Application.Services;

using FinanceSentry.Modules.Research.Domain;

/// <summary>
/// Prices a <see cref="ThesisEvent"/> that was not quoted live when it was recorded, from daily closes: the subject under
/// <see cref="SubjectQuoteSymbols"/> and the benchmark under its own ticker, each at the first close dated on or after
/// the event's UTC day (the rule the monitor anchors a drawdown to when a thesis records no entry price). A live quote
/// read days later would stamp a July event with a December price. Both legs read the same rule, so a weekend coin event
/// pairs the coin's own day with the benchmark's next trading day. One instance per batch: each symbol's closes are
/// fetched once, from <paramref name="since"/>.
/// </summary>
public sealed class EventDayPricer(IMarketDataService marketData, DateOnly since)
{
    private readonly Dictionary<string, IReadOnlyList<DailyClose>> closesBySymbol = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The subject and benchmark closes for the event's day, or null while either has no close yet.</summary>
    public async Task<(decimal Subject, decimal Benchmark)?> PriceAsync(
        ThesisEvent thesisEvent, SubjectQuoteSymbols symbols, CancellationToken ct)
    {
        var subject = await CloseAsync(symbols.For(thesisEvent.Ticker), thesisEvent.Timestamp, ct);
        var benchmark = await CloseAsync(thesisEvent.BenchmarkTicker, thesisEvent.Timestamp, ct);
        return subject is { } s && benchmark is { } b ? (s, b) : null;
    }

    private async Task<decimal?> CloseAsync(string symbol, DateTimeOffset at, CancellationToken ct)
    {
        if (!closesBySymbol.TryGetValue(symbol, out var closes))
        {
            closes = await marketData.GetDailyClosesAsync(symbol, since, ct);
            closesBySymbol[symbol] = closes;
        }

        var day = DateOnly.FromDateTime(at.UtcDateTime);
        return closes
            .Where(c => c.Date >= day && c.Close > 0m)
            .OrderBy(c => c.Date)
            .Select(c => (decimal?)c.Close)
            .FirstOrDefault();
    }
}
