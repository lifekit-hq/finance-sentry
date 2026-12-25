namespace FinanceSentry.Modules.Research.Infrastructure.Sources;

using System.Text.Json;
using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.Research.Application.Services;
using Microsoft.Extensions.Logging;

/// <summary>
/// Current valuation metrics from Yahoo's <c>quoteSummary</c> modules (feature 030, R3): trailing/
/// forward P/E and dividend yield (<c>summaryDetail</c>), market cap and quote type (<c>price</c>), EBITDA, debt,
/// cash and consensus target (<c>financialData</c>), sector/industry (<c>assetProfile</c>). EV/EBITDA is built on
/// <see cref="ValuationBridge.EnterpriseValue"/>, never on Yahoo's <c>enterpriseValue</c>. Same crumb + cookie dance
/// as the analyst/earnings clients; registered as a singleton so the crumb is reused. Price and staleness are refined
/// against the shared quote path so they match the rest of the app (FR-006). Non-equity quote types return
/// <c>NotApplicable</c>.
/// </summary>
public sealed class YahooValuationDataService(
    IHttpClientFactory httpFactory,
    IMarketDataService marketData,
    ILogger<YahooValuationDataService> logger,
    TimeProvider clock) : IValuationDataService
{
    public const string HttpClientName = "yahoo-valuation";

    private const string CookieSeedUrl = "https://fc.yahoo.com/";
    private const string CrumbUrl = "https://query1.finance.yahoo.com/v1/test/getcrumb";
    private const string Modules = "price,summaryDetail,defaultKeyStatistics,financialData,assetProfile";
    private const int MaxPeers = 6;

    private static readonly TimeSpan SessionOpenUtc = new(13, 30, 0);
    private static readonly TimeSpan StalenessMargin = TimeSpan.FromDays(1);
    private static readonly TimeSpan CrumbTtl = TimeSpan.FromMinutes(30);

    private readonly SemaphoreSlim crumbLock = new(1, 1);

    private string? crumb;
    private DateTimeOffset crumbFetchedAt;

    public async Task<ValuationCurrentMetrics?> GetCurrentMetricsAsync(string ticker, CancellationToken ct = default)
    {
        var upper = ticker.Trim().ToUpperInvariant();
        if (upper.Length == 0)
        {
            return null;
        }

        var client = httpFactory.CreateClient(HttpClientName);
        var crumbValue = await GetCrumbAsync(client, forceRefresh: false, ct);
        if (crumbValue is null)
        {
            logger.LogWarning("Yahoo crumb acquisition failed — cannot fetch valuation for {Ticker}", LogValue.Escape(upper));
            return null;
        }

        var url = $"https://query1.finance.yahoo.com/v10/finance/quoteSummary/{Uri.EscapeDataString(upper)}"
            + $"?modules={Modules}&crumb={Uri.EscapeDataString(crumbValue)}";

        try
        {
            using var response = await client.GetAsync(url, ct);
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                var refreshed = await GetCrumbAsync(client, forceRefresh: true, ct);
                if (refreshed is null)
                {
                    return null;
                }

                return await GetCurrentMetricsAsync(upper, ct);
            }

            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync(ct);
            var parsed = Parse(json, upper, clock.GetUtcNow());
            if (parsed is null || parsed.NotApplicable)
            {
                return parsed;
            }

            // Refine the price against the shared quote path so it matches the rest of the app. Staleness is the
            // age of that price, not the market state: a CLOSED-session quote from the last session is fresh.
            var quotes = await marketData.GetQuotesAsync([upper], ct);
            if (quotes.TryGetValue(upper, out var quote))
            {
                return parsed with
                {
                    Price = quote.Price,
                    IsStale = IsPriceStale(quote.SourcePriceTime, clock.GetUtcNow()),
                    PriceAsOf = quote.SourcePriceTime ?? quote.FetchedAt,
                };
            }

            return parsed;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Yahoo valuation fetch failed for {Ticker}", LogValue.Escape(upper));
            return null;
        }
    }

    public async Task<IReadOnlyList<string>> GetPeerSymbolsAsync(string ticker, CancellationToken ct = default)
    {
        var upper = ticker.Trim().ToUpperInvariant();
        if (upper.Length == 0)
        {
            return [];
        }

        var client = httpFactory.CreateClient(HttpClientName);
        var url = $"https://query1.finance.yahoo.com/v6/finance/recommendationsbysymbol/{Uri.EscapeDataString(upper)}";

        try
        {
            using var response = await client.GetAsync(url, ct);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync(ct);
            return ParsePeers(json, upper);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Yahoo peer lookup failed for {Ticker}", LogValue.Escape(upper));
            return [];
        }
    }

    /// <summary>
    /// Parses a <c>quoteSummary</c> valuation response. Public + static so the contract test can assert
    /// the JSON shape against a recorded fixture. Every ratio is optional-tolerant; a missing field is
    /// <c>null</c>, never zero. Returns <c>null</c> if the result block is absent. EV/EBITDA of a filer quoted in
    /// another currency than it reports in reads the process-wide rate table in force at the call.
    /// </summary>
    public static ValuationCurrentMetrics? Parse(string json, string ticker, DateTimeOffset? now = null)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (!root.TryGetProperty("quoteSummary", out var summary) ||
            !summary.TryGetProperty("result", out var results) ||
            results.ValueKind is not JsonValueKind.Array ||
            results.GetArrayLength() == 0)
        {
            return null;
        }

        var upper = ticker.Trim().ToUpperInvariant();
        var result = results[0];

        var price = result.TryGetProperty("price", out var priceModule) ? priceModule : default;
        var summaryDetail = result.TryGetProperty("summaryDetail", out var sd) ? sd : default;
        var keyStats = result.TryGetProperty("defaultKeyStatistics", out var ks) ? ks : default;
        var financialData = result.TryGetProperty("financialData", out var fd) ? fd : default;
        var assetProfile = result.TryGetProperty("assetProfile", out var ap) ? ap : default;

        var quoteType = ReadString(price, "quoteType");
        if (!string.IsNullOrEmpty(quoteType) &&
            !string.Equals(quoteType, "EQUITY", StringComparison.OrdinalIgnoreCase))
        {
            return new ValuationCurrentMetrics(
                upper, null, null, null, null, null, null, IsStale: false, NotApplicable: true, null, null);
        }

        var trailingPe = ReadRaw(summaryDetail, "trailingPE");
        var forwardPe = ReadRaw(summaryDetail, "forwardPE") ?? ReadRaw(keyStats, "forwardPE");
        var dividendYield = ReadRaw(summaryDetail, "dividendYield");
        var ebitda = ReadRaw(financialData, "ebitda");
        var consensusTarget = ReadRaw(financialData, "targetMeanPrice");
        var marketPrice = ReadRaw(price, "regularMarketPrice");

        var metrics = new ValuationCurrentMetrics(
            upper,
            marketPrice,
            trailingPe,
            forwardPe,
            EvToEbitda: null,
            dividendYield,
            consensusTarget,
            IsStale: IsPriceStale(ReadUnixTime(price, "regularMarketTime"), now ?? DateTimeOffset.UtcNow),
            NotApplicable: false,
            ReadString(assetProfile, "sector"),
            ReadString(assetProfile, "industry"),
            ReadString(price, "longName") ?? ReadString(price, "shortName"),
            TargetLow: ReadRaw(financialData, "targetLowPrice"),
            TargetHigh: ReadRaw(financialData, "targetHighPrice"),
            AnalystCount: ReadRaw(financialData, "numberOfAnalystOpinions") is { } count ? (int)count : null,
            Currency: ReadString(price, "currency"),
            MarketCap: ReadRaw(price, "marketCap") ?? ReadRaw(summaryDetail, "marketCap"),
            Comps: new ValuationCompsInputs(
                ebitda,
                ReadRaw(financialData, "totalRevenue"),
                ReadRaw(financialData, "revenueGrowth"),
                ReadRaw(financialData, "ebitdaMargins"),
                ReadRaw(keyStats, "priceToBook"),
                ReadRaw(keyStats, "trailingEps"),
                ReadRaw(keyStats, "bookValue"),
                ReadRaw(financialData, "totalDebt"),
                ReadRaw(financialData, "totalCash"),
                ReadRaw(keyStats, "impliedSharesOutstanding"),
                ReadString(financialData, "financialCurrency")),
            Beta: ReadRaw(summaryDetail, "beta") ?? ReadRaw(keyStats, "beta"));

        // The comps tool's enterprise value, so a snapshot's EV/EBITDA is the figure its peers are compared on.
        return metrics with
        {
            EvToEbitda = ValuationBridge.EnterpriseValue(metrics).Value is { } ev && ebitda is { } eb && eb != 0m
                ? decimal.Round(ev / eb, 2)
                : null,
        };
    }

    private static IReadOnlyList<string> ParsePeers(string json, string self)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (!root.TryGetProperty("finance", out var finance) ||
            !finance.TryGetProperty("result", out var results) ||
            results.ValueKind is not JsonValueKind.Array ||
            results.GetArrayLength() == 0 ||
            !results[0].TryGetProperty("recommendedSymbols", out var recs) ||
            recs.ValueKind is not JsonValueKind.Array)
        {
            return [];
        }

        var peers = new List<string>();
        foreach (var rec in recs.EnumerateArray())
        {
            var symbol = ReadString(rec, "symbol")?.Trim().ToUpperInvariant();
            if (!string.IsNullOrEmpty(symbol) && symbol != self && !peers.Contains(symbol))
            {
                peers.Add(symbol);
            }

            if (peers.Count >= MaxPeers)
            {
                break;
            }
        }

        return peers;
    }

    // Yahoo wraps numeric fields as { "raw": <number>, "fmt": "<string>" }.
    /// <summary>
    /// A price is stale when it is older than the last trading session plus a margin, never because the market is
    /// closed. The last session is the most recent weekday whose US open has passed; the margin of one day covers an
    /// earlier-in-the-day exchange. An unknown price time is stale. Known limits: there is no holiday calendar, so a
    /// quote from before a Monday US market holiday reads stale until the next session opens, and the session open is
    /// a fixed UTC hour (13:30) that ignores daylight saving.
    /// </summary>
    internal static bool IsPriceStale(DateTimeOffset? priceTime, DateTimeOffset now)
    {
        if (priceTime is not { } time)
        {
            return true;
        }

        var utc = now.UtcDateTime;
        var day = utc.TimeOfDay >= SessionOpenUtc ? utc.Date : utc.Date.AddDays(-1);
        while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            day = day.AddDays(-1);
        }

        return time.UtcDateTime < day - StalenessMargin;
    }

    private static DateTimeOffset? ReadUnixTime(JsonElement parent, string property)
    {
        if (parent.ValueKind is not JsonValueKind.Object || !parent.TryGetProperty(property, out var el))
        {
            return null;
        }

        if (el.ValueKind is JsonValueKind.Object && el.TryGetProperty("raw", out var raw))
        {
            el = raw;
        }

        return el.ValueKind is JsonValueKind.Number && el.TryGetInt64(out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;
    }

    private static decimal? ReadRaw(JsonElement parent, string property)
    {
        if (parent.ValueKind is not JsonValueKind.Object ||
            !parent.TryGetProperty(property, out var el) ||
            el.ValueKind is not JsonValueKind.Object ||
            !el.TryGetProperty("raw", out var raw) ||
            raw.ValueKind is not JsonValueKind.Number ||
            !raw.TryGetDecimal(out var value))
        {
            return null;
        }

        return value;
    }

    private static string? ReadString(JsonElement parent, string property)
        => parent.ValueKind is JsonValueKind.Object
            && parent.TryGetProperty(property, out var el)
            && el.ValueKind is JsonValueKind.String
            ? el.GetString()
            : null;

    private async Task<string?> GetCrumbAsync(HttpClient client, bool forceRefresh, CancellationToken ct)
    {
        if (!forceRefresh && crumb is not null && DateTimeOffset.UtcNow - crumbFetchedAt < CrumbTtl)
        {
            return crumb;
        }

        await crumbLock.WaitAsync(ct);
        try
        {
            if (!forceRefresh && crumb is not null && DateTimeOffset.UtcNow - crumbFetchedAt < CrumbTtl)
            {
                return crumb;
            }

            try
            {
                using var seed = await client.GetAsync(CookieSeedUrl, ct);
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Yahoo cookie seed request failed (non-fatal)");
            }

            using var response = await client.GetAsync(CrumbUrl, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Yahoo getcrumb returned {Status}", (int)response.StatusCode);
                return null;
            }

            var value = (await response.Content.ReadAsStringAsync(ct)).Trim();
            if (string.IsNullOrEmpty(value) || value.Contains('<'))
            {
                logger.LogWarning("Yahoo getcrumb returned an unexpected body");
                return null;
            }

            crumb = value;
            crumbFetchedAt = DateTimeOffset.UtcNow;
            return crumb;
        }
        finally
        {
            crumbLock.Release();
        }
    }
}
