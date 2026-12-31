namespace FinanceSentry.Modules.Research.Infrastructure.Sources;

using System.Text.Json;
using System.Text.RegularExpressions;
using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.Research.Application.Services.Etf;
using FinanceSentry.Modules.Research.Infrastructure.Caching;
using Microsoft.Extensions.Logging;

/// <summary>
/// <see cref="IHoldingListingResolver"/> over Yahoo's symbol search (<c>v1/finance/search</c>, no crumb), on the valuation
/// client. A search for the listed symbol tells a money-market fund (cash). Otherwise the search for its bare code, the
/// part before the exchange suffix, finds the same code listed as an equity: 005930.KQ, a KOSDAQ fund stub, resolves to
/// 005930.KS. Yahoo does not return the stub itself from search, so the code is the key, never the suffix. A code can
/// name different companies on different markets, so a candidate must also share a distinctive word with the holding's
/// name when the source gave one. Answers are cached for a day; a failed read is not cached and resolves nothing.
/// </summary>
public sealed partial class YahooHoldingListingResolver(
    IHttpClientFactory httpFactory,
    TimeProvider clock,
    ILogger<YahooHoldingListingResolver> logger) : IHoldingListingResolver, IDisposable
{
    public const string HttpClientName = YahooValuationDataService.HttpClientName;

    private const string SearchUrl = "https://query1.finance.yahoo.com/v1/finance/search";
    private const int QuotesCount = 10;
    private const int MaxCached = 2_000;
    private const int MinNameTokenLength = 2;

    private static readonly TimeSpan Ttl = TimeSpan.FromDays(1);

    // Search types a money-market fund MONEY_MARKET; quoteSummary and the chart type it MONEYMARKET.
    private static readonly HashSet<string> CashQuoteTypes = new(StringComparer.OrdinalIgnoreCase) { "MONEY_MARKET", "MONEYMARKET" };

    // Legal forms and filler words every company name may carry: two names agreeing only on these are not one company.
    private static readonly HashSet<string> GenericNameWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "ab", "ag", "and", "asa", "bhd", "class", "co", "company", "corp", "corporation", "de", "group", "holding",
        "holdings", "inc", "incorporated", "kk", "limited", "ltd", "nv", "of", "oyj", "plc", "pt", "sa", "se", "spa",
        "tbk", "the",
    };

    private readonly TtlCache<HoldingListing> cache = new(clock, Ttl, MaxCached);

    public Task<HoldingListing> ResolveAsync(string symbol, string? name, CancellationToken ct)
    {
        var listed = symbol.Trim().ToUpperInvariant();
        return listed.Length == 0
            ? Task.FromResult(HoldingListing.Unresolved)
            : cache.GetOrFetchAsync($"{listed}\n{name?.Trim()}", token => ReadAsync(listed, name, token), ct);
    }

    public void Dispose() => cache.Dispose();

    /// <summary>
    /// Decides from the two search responses: <paramref name="listedJson"/> for the listed symbol and
    /// <paramref name="codeJson"/> for its bare code (the same response when the symbol has no suffix). Public and static
    /// so recorded responses pin the shape.
    /// </summary>
    public static HoldingListing Decide(string listedSymbol, string? name, string listedJson, string codeJson)
    {
        var listed = listedSymbol.Trim().ToUpperInvariant();
        if (ParseQuotes(listedJson).Any(q => q.Symbol == listed && CashQuoteTypes.Contains(q.QuoteType)))
        {
            return HoldingListing.Cash;
        }

        var code = Code(listed);
        var nameWords = NameWords(name);
        var equity = ParseQuotes(codeJson).FirstOrDefault(q =>
            q.Symbol != listed
            && string.Equals(q.QuoteType, "EQUITY", StringComparison.OrdinalIgnoreCase)
            && Code(q.Symbol) == code
            && (nameWords.Count == 0 || NameWords(q.Name).Overlaps(nameWords)));
        return equity is null ? HoldingListing.Unresolved : HoldingListing.Equity(equity.Symbol);
    }

    /// <summary>The bare code of a Yahoo symbol: everything before the exchange suffix (005930.KQ is 005930).</summary>
    public static string Code(string symbol)
    {
        var dot = symbol.IndexOf('.', StringComparison.Ordinal);
        return dot > 0 ? symbol[..dot] : symbol;
    }

    private async Task<(HoldingListing Value, bool Cacheable)> ReadAsync(string listed, string? name, CancellationToken ct)
    {
        try
        {
            var client = httpFactory.CreateClient(HttpClientName);
            var listedJson = await SearchAsync(client, listed, ct);
            var code = Code(listed);
            var codeJson = code == listed ? listedJson : await SearchAsync(client, code, ct);
            return (Decide(listed, name, listedJson, codeJson), true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Yahoo search could not resolve the listing of holding {Symbol}", LogValue.Escape(listed));
            return (HoldingListing.Unresolved, false);
        }
    }

    private static async Task<string> SearchAsync(HttpClient client, string query, CancellationToken ct)
    {
        var url = $"{SearchUrl}?q={Uri.EscapeDataString(query)}&quotesCount={QuotesCount}&newsCount=0";
        using var response = await client.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
    }

    private static List<SearchQuote> ParseQuotes(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var quotes = new List<SearchQuote>();
        if (!doc.RootElement.TryGetProperty("quotes", out var list) || list.ValueKind is not JsonValueKind.Array)
        {
            return quotes;
        }

        foreach (var quote in list.EnumerateArray())
        {
            if (ReadString(quote, "symbol") is { Length: > 0 } symbol)
            {
                quotes.Add(new SearchQuote(
                    symbol.Trim().ToUpperInvariant(),
                    ReadString(quote, "quoteType") ?? string.Empty,
                    ReadString(quote, "longname") ?? ReadString(quote, "shortname")));
            }
        }

        return quotes;
    }

    private static HashSet<string> NameWords(string? name) =>
        string.IsNullOrWhiteSpace(name)
            ? []
            : NonWordRun().Split(name)
                .Where(w => w.Length >= MinNameTokenLength && !GenericNameWords.Contains(w))
                .Select(w => w.ToLowerInvariant())
                .ToHashSet();

    private static string? ReadString(JsonElement parent, string property) =>
        parent.ValueKind is JsonValueKind.Object
        && parent.TryGetProperty(property, out var el)
        && el.ValueKind is JsonValueKind.String
            ? el.GetString()
            : null;

    [GeneratedRegex(@"[^\p{L}\p{Nd}]+")]
    private static partial Regex NonWordRun();

    private sealed record SearchQuote(string Symbol, string QuoteType, string? Name);
}
