namespace FinanceSentry.Modules.Research.Tests;

using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;

/// <summary>
/// Readings from the Yahoo chart endpoint on 2026-12-24, rounded to four places: each coin under its dollar pair beside
/// the listed security that answers to the coin's bare symbol, plus Micron and the SPY benchmark. The bare ETH is the
/// Grayscale Ethereum Mini Trust ETF and the bare XRP the Bitwise XRP ETF; the bare SOL is an equity with no quote and
/// no closes, so it has no row. Coins trade every day; MU, SPY and the funds skip the weekend of 19-20 December.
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
            ["SPY"] = Daily(
                (14, 697.43m), (15, 688.57m), (16, 696.15m), (17, 719.14m), (18, 727.39m),
                (21, 731.48m), (22, 728.70m), (23, 734.44m), (24, 740.21m)),
        };

    public static IMarketDataService MarketData() => new ReadingsMarketData();

    private static IReadOnlyList<DailyClose> Daily(params (int Day, decimal Close)[] closes)
        => closes.Select(c => new DailyClose(new DateOnly(2026, 12, c.Day), c.Close)).ToList();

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
