namespace FinanceSentry.Modules.Research.Tests;

using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;

/// <summary>
/// Readings from the Yahoo chart endpoint on 2026-12-24, rounded to four places: each coin under its dollar pair beside
/// the listed security that answers to the coin's bare symbol, plus Micron and the SPY benchmark. The bare ETH is the
/// Grayscale Ethereum Mini Trust ETF and the bare XRP the Bitwise XRP ETF; the bare SOL is an equity with no quote and
/// no closes, so it has no row. BITW, the Bitwise 10 Crypto Index Fund that can stand in for a CRYPTO umbrella ticker
/// (which the endpoint answers with 404, so it has no row), was read on 2026-12-26 for the same days. Coins trade every
/// day; MU, SPY and the funds skip the weekend of 19-20 December.
/// </summary>
internal static class CoinPairReadings
{
    public static readonly IReadOnlyDictionary<string, decimal> LiveQuotes = new Dictionary<string, decimal>
    {
        ["ETH-USD"] = 1569.32m,
        ["ETH"] = 15.02m,
        ["XRP-USD"] = 0.8117m,
        ["XRP"] = 9.113m,
        ["SOL-USD"] = 60.99m,
        ["MU"] = 760.19m,
        ["BITW"] = 32.29m,
        ["SPY"] = 740.21m,
    };

    public static readonly IReadOnlyDictionary<string, IReadOnlyList<DailyClose>> Closes =
        new Dictionary<string, IReadOnlyList<DailyClose>>
        {
            ["ETH-USD"] = Daily(
                (14, 1383.4368m), (15, 1379.5851m), (16, 1358.8394m), (17, 1435.2389m), (18, 1514.7931m),
                (19, 1563.3582m), (20, 1540.1575m), (21, 1485.6740m), (22, 1545.0103m), (23, 1524.1122m),
                (24, 1569.3199m)),
            ["ETH"] = Daily(
                (14, 13.66m), (15, 13.38m), (16, 12.91m), (17, 14.21m), (18, 14.29m),
                (21, 14.03m), (22, 14.53m), (23, 14.53m), (24, 15.02m)),
            ["SOL-USD"] = Daily(
                (14, 55.7936m), (15, 54.8685m), (16, 54.1541m), (17, 55.9877m), (18, 57.6936m),
                (19, 60.2820m), (20, 59.4429m), (21, 58.0067m), (22, 60.4073m), (23, 59.1451m),
                (24, 60.9900m)),
            ["MU"] = Daily(
                (14, 739.65m), (15, 743.26m), (16, 801.79m), (17, 859.81m), (18, 806.37m),
                (21, 800.00m), (22, 773.92m), (23, 771.03m), (24, 760.19m)),
            ["BITW"] = Daily(
                (14, 30.10m), (15, 29.44m), (16, 28.43m), (17, 30.17m), (18, 29.94m),
                (21, 29.33m), (22, 30.87m), (23, 30.869m), (24, 32.29m)),
            ["SPY"] = Daily(
                (14, 697.43m), (15, 688.57m), (16, 696.15m), (17, 719.14m), (18, 727.39m),
                (21, 731.48m), (22, 728.70m), (23, 734.44m), (24, 740.21m)),
        };

    /// <summary>
    /// Daily bars from the same endpoint, read on 2026-12-25: the last three complete sessions of XRP under its pair
    /// (a UTC day each) and of the Bitwise XRP ETF (New York, opening 09:30) that answers to the bare XRP, rounded to
    /// four places. Each time is the bar's start in epoch seconds beside its exchange's offset.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, PriceBarSeries> DailyBars = new Dictionary<string, PriceBarSeries>
    {
        ["XRP-USD"] = new("USD", "UTC",
        [
            new(1797897600, 0, 0.7538m, 0.7964m, 0.7352m, 0.7794m, 1634357214),
            new(1797984000, 0, 0.7794m, 0.7794m, 0.7547m, 0.7746m, 1334761382),
            new(1798070400, 0, 0.7746m, 0.8228m, 0.7716m, 0.8122m, 2713675798),
        ]),
        ["XRP"] = new("USD", "America/New_York",
        [
            new(1797949800, -18000, 8.27m, 8.58m, 8.195m, 8.58m, 1077800),
            new(1798036200, -18000, 8.47m, 8.645m, 8.39m, 8.61m, 869500),
            new(1798122600, -18000, 8.86m, 9.20m, 8.83m, 9.14m, 1626600),
        ]),
    };

    public static IMarketDataService MarketData() => new ReadingsMarketData();

    /// <summary>The closes above as the chart source's series, whatever the range asked for.</summary>
    public static IPriceHistoryService PriceHistorySource() => new ReadingsPriceHistory();

    /// <summary>The daily bars above, whatever the interval and range asked for.</summary>
    public static IPriceBarService PriceBarSource() => new ReadingsPriceBars();

    private static IReadOnlyList<DailyClose> Daily(params (int Day, decimal Close)[] closes)
        => closes.Select(c => new DailyClose(new DateOnly(2026, 12, c.Day), c.Close)).ToList();

    private sealed class ReadingsPriceHistory : IPriceHistoryService
    {
        public Task<PriceHistory> GetAsync(string yahooTicker, string range, CancellationToken ct = default)
            => Task.FromResult(Closes.TryGetValue(yahooTicker, out var closes) ? new PriceHistory("USD", closes) : PriceHistory.Empty);
    }

    private sealed class ReadingsPriceBars : IPriceBarService
    {
        public Task<PriceBarSeries> GetAsync(string yahooTicker, string interval, string sourceRange, CancellationToken ct = default)
            => Task.FromResult(DailyBars.TryGetValue(yahooTicker, out var bars) ? bars : PriceBarSeries.Empty);
    }

    private sealed class ReadingsMarketData : IMarketDataService
    {
        public Task<IReadOnlyDictionary<string, QuoteCacheEntry>> GetQuotesAsync(
            IReadOnlyCollection<string> tickers, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyDictionary<string, QuoteCacheEntry>>(tickers
                .Where(LiveQuotes.ContainsKey)
                .ToDictionary(t => t, t => new QuoteCacheEntry { Ticker = t, Price = LiveQuotes[t], Currency = "USD" }));

        public Task<IReadOnlyList<DailyClose>> GetDailyClosesAsync(
            string ticker, DateOnly since, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<DailyClose>>(
                Closes.TryGetValue(ticker, out var closes) ? closes.Where(c => c.Date >= since).ToList() : []);
    }
}
