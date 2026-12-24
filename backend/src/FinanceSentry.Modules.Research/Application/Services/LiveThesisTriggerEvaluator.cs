namespace FinanceSentry.Modules.Research.Application.Services;

using FinanceSentry.Core.Domain;
using FinanceSentry.Modules.Research.Application.Services.Fundamentals;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;

/// <summary>
/// The I/O half of evaluating an invalidation trigger: fetches exactly what the trigger reads — the subject's
/// fundamentals, its daily closes since the thesis was opened, or the subject plus its benchmark over the
/// trailing window a relative return needs — and hands it to the pure
/// <see cref="ThesisBreakEvaluator"/>. Every read is cached by ticker for the lifetime of the instance, so
/// one unit of work (a monitor run over many theses, one save) asks each provider once.
///
/// Created per unit of work: the monitor run (<c>RunThesisMonitorCommandHandler</c>) makes one for the run;
/// the save-time breach guard (#1571) takes the scoped one, which lives for the request.
/// </summary>
/// <param name="coinSymbols">
/// The coins the owner holds on a crypto venue (SOL, ETH). Their closes are read under the coin's dollar pair
/// (<c>SOL-USD</c>): the price source quotes the bare symbol as an unrelated listed security (SOL a delisted
/// stock, ETH and XRP exchange-traded funds). The monitor passes them; the save-time guard checks no price
/// trigger, so it needs none.
/// </param>
public sealed class LiveThesisTriggerEvaluator(
    IFundamentalsService fundamentals, IMarketDataService marketData, IReadOnlySet<string>? coinSymbols = null)
{
    /// <summary>
    /// Newest datapoints per concept to read. Two fiscal years of quarters plus the two 10-Ks that close them
    /// (3 + 3 + 2) is the minimum that lets a derived fiscal fourth quarter pair with the one a year earlier
    /// (#1571); the padding above it covers a filer mid-way through the next year.
    /// </summary>
    public const int MaxFundamentalsPerConcept = 12;

    // Calendar-day padding over a trading-day count so weekends/holidays don't starve the window
    // (same 1.5x heuristic Radar's StructureQueryService.LookbackSince uses).
    private const decimal RelativeReturnLookbackPaddingFactor = 1.5m;
    private const int RelativeReturnLookbackPaddingDays = 10;

    private readonly Dictionary<string, FundamentalsResult> fundamentalsByTicker =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, IReadOnlyList<DailyClose>> closesByKey =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The fundamentals reads this instance has made, by subject ticker — the coverage behind a trigger the
    /// run could not evaluate (#837), so "no data" can say which providers were asked and why none answered.
    /// </summary>
    public IReadOnlyDictionary<string, FundamentalsResult> FundamentalsRead => fundamentalsByTicker;

    /// <summary>
    /// Evaluates one trigger of <paramref name="thesis"/> against current data. Cheap to call repeatedly:
    /// triggers sharing a subject share its fetch.
    /// </summary>
    public Task<TriggerVerdict> EvaluateAsync(
        ThesisInvalidationTrigger trigger, InvestmentThesis thesis, CancellationToken ct)
        => EvaluateAsync(trigger, thesis.Ticker, thesis.CreatedAt, thesis.EntryPrice, ct);

    /// <summary>
    /// Evaluates one trigger against current data for a subject that is not (yet) a stored thesis — the save
    /// path checks what it is about to write, with <paramref name="since"/> the moment the thesis was opened.
    /// </summary>
    public async Task<TriggerVerdict> EvaluateAsync(
        ThesisInvalidationTrigger trigger,
        string thesisTicker,
        DateTimeOffset since,
        decimal? entryPrice,
        CancellationToken ct)
    {
        var subject = trigger.ProxyTicker ?? thesisTicker;

        if (ThesisMetric.IsRelativeMetric(trigger.Metric))
        {
            // Needs windowDays + consecutivePeriods of trailing trading-day history, which can
            // reach further back than the thesis itself — unlike price_return/drawdown, this isn't
            // measured "since entry".
            var lookback = RelativeReturnLookbackSince(trigger);
            var subjectCloses = await ClosesAsync(subject, lookback, ct, cacheKey: $"{subject}::relative_return");
            var benchmarkCloses = await ClosesAsync(
                trigger.BenchmarkTicker!, lookback, ct, cacheKey: $"{trigger.BenchmarkTicker}::relative_return");

            return ThesisBreakEvaluator.Evaluate(trigger, since, [], subjectCloses, entryPrice, benchmarkCloses);
        }

        if (ThesisMetric.IsPriceMetric(trigger.Metric))
        {
            return ThesisBreakEvaluator.Evaluate(
                trigger, since, [], await ClosesAsync(subject, since, ct), entryPrice);
        }

        var result = await FundamentalsAsync(subject, ct);
        return ThesisBreakEvaluator.Evaluate(trigger, since, result.Facts, []);
    }

    private static DateTimeOffset RelativeReturnLookbackSince(ThesisInvalidationTrigger trigger)
    {
        var tradingDays = trigger.WindowDays!.Value + trigger.ConsecutivePeriods;
        var calendarDays = (int)Math.Ceiling(tradingDays * RelativeReturnLookbackPaddingFactor)
            + RelativeReturnLookbackPaddingDays;
        return DateTimeOffset.UtcNow.AddDays(-calendarDays);
    }

    private async Task<FundamentalsResult> FundamentalsAsync(string ticker, CancellationToken ct)
    {
        if (fundamentalsByTicker.TryGetValue(ticker, out var cached))
        {
            return cached;
        }

        var result = await fundamentals.GetFundamentalsAsync(ticker, MaxFundamentalsPerConcept, ct);
        fundamentalsByTicker[ticker] = result;
        return result;
    }

    private async Task<IReadOnlyList<DailyClose>> ClosesAsync(
        string ticker, DateTimeOffset since, CancellationToken ct, string? cacheKey = null)
    {
        var key = cacheKey ?? ticker;
        if (closesByKey.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var symbol = coinSymbols?.Contains(ticker) == true
            ? DossierTickers.ToChartTicker(ticker, AssetClassNormalizer.Crypto)
            : ticker;
        var closes = await marketData.GetDailyClosesAsync(symbol, DateOnly.FromDateTime(since.UtcDateTime), ct);
        closesByKey[key] = closes;
        return closes;
    }
}
