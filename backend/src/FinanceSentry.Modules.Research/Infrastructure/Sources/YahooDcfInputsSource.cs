namespace FinanceSentry.Modules.Research.Infrastructure.Sources;

using System.Globalization;
using System.Text.Json;
using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Infrastructure.Caching;
using Microsoft.Extensions.Logging;

/// <summary>
/// The DCF's statement history from Yahoo's fundamentals timeseries (#1269): the same key-less endpoint and HTTP
/// client the fundamentals chain's Yahoo source reads, asked for the income-statement and cash-flow lines the chain
/// does not carry (tax provision, pretax income, total unusual items, interest expense, depreciation, depletion and
/// amortization, capital expenditure, change in working capital, interest paid), the balance sheet's equity-accounted
/// investments, and the lines that tell bought growth from organic growth (share count, cash paid for businesses,
/// goodwill, total assets, cash raised by issuing shares). One provider and one annual basis, so no ratio mixes
/// sources. Quarterly revenue is read only to build the trailing-twelve-month base year. A line Yahoo carries under
/// more than one series name comes from one series for every period: the first of its ranked list with an annual point
/// (revenue from <see cref="YahooRevenueSeries.Ranked"/>, for the quarters too; depreciation from
/// <see cref="DepreciationSeries"/>; the share count from <see cref="ShareCountSeries"/>; interest paid from
/// <see cref="InterestPaidSeries"/>).
/// Every point names its currency, and the history's currency is the one they all name: a foreign filer's statements
/// can be in another currency than the quoteSummary reporting currency the equity bridge reads its debt and cash in.
/// Results (and "no data") are cached per ticker for 12 hours; a failure is not cached.
/// </summary>
public sealed class YahooDcfInputsSource(
    IHttpClientFactory httpFactory,
    TimeProvider clock,
    ILogger<YahooDcfInputsSource> logger) : IDcfInputsSource, IDisposable
{
    private const string AnnualPrefix = "annual";
    private const string QuarterlyPrefix = "quarterly";
    private const string AnnualPeriodType = "12M";
    private const string QuarterlyPeriodType = "3M";
    private const int HistoryYears = 7;
    private const int MaxAnnualPeriods = 6;
    private const int QuartersInYear = 4;
    private const int TtmWindowMinDays = 240;
    private const int TtmWindowMaxDays = 300;
    private const int MaxCachedTickers = 5_000;

    private static readonly TimeSpan ResultTtl = TimeSpan.FromHours(12);

    // The series carrying depreciation, most preferred first. DepreciationAmortizationDepletion is the whole non-cash
    // charge for long-lived assets. In December 2026 DepreciationAndAmortization had no points for some filers that
    // report depletion (XOM, EOG, FCX) and left it out for others (WPM, VMC, CNQ). Depletion is deducted in operating
    // income like depreciation, and the capital expenditure line pays for the reserves it uses up, so it counts fully
    // in the add-back.
    private static readonly IReadOnlyList<string> DepreciationSeries =
        ["DepreciationAmortizationDepletion", "DepreciationAndAmortization"];

    // Shares outstanding rise when a filer pays a seller in treasury shares; the issued count, which includes them,
    // does not.
    private static readonly IReadOnlyList<string> ShareCountSeries = ["OrdinarySharesNumber", "ShareIssued"];

    // The series carrying cash interest paid, most preferred first: a US filer's supplemental disclosure, then an IFRS
    // filer's operating or financing line, which it chooses between. Operating ranks above financing because a filer
    // that reports both may put other payments in the financing one: in December 2026 Eni's InterestPaidCFF held the
    // coupons of its perpetual hybrid bonds (310 million euros in 2025, 138 million in 2024), which are equity, not
    // the debt the interest is measured against. The operating and financing lines are outflows, so they are negative.
    private static readonly IReadOnlyList<string> InterestPaidSeries =
        ["InterestPaidSupplementalData", "InterestPaidCFO", "InterestPaidCFF"];

    private static readonly string[] AnnualSeries =
    [
        .. YahooRevenueSeries.Ranked, "OperatingIncome", "TaxProvision", "PretaxIncome", "TotalUnusualItems",
        "InterestExpense", .. DepreciationSeries, "CapitalExpenditure", "ChangeInWorkingCapital",
        "LongTermEquityInvestment", .. ShareCountSeries, "PurchaseOfBusiness", "Goodwill", "TotalAssets",
        "IssuanceOfCapitalStock", .. InterestPaidSeries,
    ];

    private static readonly string TypeQuery = string.Join(
        ',',
        AnnualSeries.Select(s => AnnualPrefix + s).Concat(YahooRevenueSeries.Ranked.Select(s => QuarterlyPrefix + s)));

    private readonly TtlCache<DcfInputs?> cache = new(clock, ResultTtl, MaxCachedTickers);

    public Task<DcfInputs?> GetAsync(string ticker, CancellationToken ct = default)
    {
        var upper = ticker.Trim().ToUpperInvariant();
        return upper.Length == 0
            ? Task.FromResult<DcfInputs?>(null)
            : cache.GetOrFetchAsync(upper, token => QueryAsync(upper, token), ct);
    }

    private async Task<(DcfInputs? Value, bool Cacheable)> QueryAsync(string upper, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var symbol = Uri.EscapeDataString(upper);
        var url = $"https://query1.finance.yahoo.com/ws/fundamentals-timeseries/v1/finance/timeseries/{symbol}"
            + $"?symbol={symbol}&type={TypeQuery}"
            + $"&period1={now.AddYears(-HistoryYears).ToUnixTimeSeconds()}&period2={now.ToUnixTimeSeconds()}";

        try
        {
            var client = httpFactory.CreateClient(YahooFundamentalsSource.HttpClientName);
            using var response = await client.GetAsync(url, ct);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync(ct);
            return (Parse(json), true);
        }
        // An HttpClient timeout is a TaskCanceledException too: only the caller's own cancellation propagates.
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Yahoo DCF inputs fetch failed for {Ticker}", LogValue.Escape(upper));
            return (null, false);
        }
    }

    /// <summary>
    /// Parses a timeseries response. Public + static so the contract test can assert the JSON shape against a
    /// recorded fixture. A point that is null, malformed or of the wrong period length is skipped, never zeroed;
    /// a period with only some lines keeps the others null. Returns <c>null</c> when there is no annual period.
    /// </summary>
    public static DcfInputs? Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("timeseries", out var timeseries) ||
            !timeseries.TryGetProperty("result", out var results) ||
            results.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var annual = new Dictionary<DateOnly, Dictionary<string, decimal>>();
        var quarterlyRevenue = new Dictionary<string, Dictionary<DateOnly, decimal>>(StringComparer.Ordinal);
        // An empty entry stands for a point that names no currency, so it makes the history's currency unknown.
        var currencies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var series in results.EnumerateArray())
        {
            var type = SeriesType(series);
            if (type is null || !series.TryGetProperty(type, out var points) || points.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            if (type.StartsWith(AnnualPrefix, StringComparison.Ordinal))
            {
                var name = type[AnnualPrefix.Length..];
                foreach (var (end, value, currency) in ReadPoints(points, AnnualPeriodType))
                {
                    currencies.Add(currency);
                    if (!annual.TryGetValue(end, out var period))
                    {
                        annual[end] = period = new Dictionary<string, decimal>(StringComparer.Ordinal);
                    }

                    period[name] = value;
                }
            }
            else if (type.StartsWith(QuarterlyPrefix, StringComparison.Ordinal))
            {
                var name = type[QuarterlyPrefix.Length..];
                if (!quarterlyRevenue.TryGetValue(name, out var quarters))
                {
                    quarterlyRevenue[name] = quarters = new Dictionary<DateOnly, decimal>();
                }

                foreach (var (end, value, currency) in ReadPoints(points, QuarterlyPeriodType))
                {
                    currencies.Add(currency);
                    quarters[end] = value;
                }
            }
        }

        if (annual.Count == 0)
        {
            return null;
        }

        // One series for every period and for the TTM: margins, capex and working capital are ratios to this
        // revenue, so a base year or a growth rate read from the other series would sit on a different basis. The
        // depreciation ratio is averaged over the years the same way, so one year without depletion would pull it down.
        var revenue = FirstServed(YahooRevenueSeries.Ranked, annual);
        var depreciation = FirstServed(DepreciationSeries, annual);
        var shareCount = FirstServed(ShareCountSeries, annual);
        var interestPaid = FirstServed(InterestPaidSeries, annual);
        var periods = annual
            .OrderByDescending(p => p.Key)
            .Take(MaxAnnualPeriods)
            .Select(p => new DcfAnnualPeriod(
                p.Key,
                Line(p.Value, revenue),
                Line(p.Value, "OperatingIncome"),
                Line(p.Value, "TaxProvision"),
                Line(p.Value, "PretaxIncome"),
                Line(p.Value, "TotalUnusualItems"),
                Line(p.Value, "InterestExpense"),
                Line(p.Value, depreciation),
                Line(p.Value, "CapitalExpenditure"),
                Line(p.Value, "ChangeInWorkingCapital"),
                Line(p.Value, "LongTermEquityInvestment"),
                Line(p.Value, shareCount),
                Line(p.Value, "PurchaseOfBusiness"),
                Line(p.Value, "Goodwill"),
                Line(p.Value, "TotalAssets"),
                Line(p.Value, "IssuanceOfCapitalStock"),
                Line(p.Value, interestPaid) is { } paid ? Math.Abs(paid) : null))
            .ToList();

        var (ttm, latestQuarter) = revenue is not null && quarterlyRevenue.TryGetValue(revenue, out var revenueQuarters)
            ? TrailingTwelveMonths(revenueQuarters)
            : (null, null);
        var statementCurrency = currencies.Count == 1 && currencies.Single() is { Length: > 0 } only ? only.ToUpperInvariant() : null;
        return new DcfInputs(periods, ttm, latestQuarter, statementCurrency);
    }

    // The four newest quarters count only when they really are consecutive: the first and last end ~9 months apart.
    private static (decimal? Revenue, DateOnly? LatestEnd) TrailingTwelveMonths(Dictionary<DateOnly, decimal> quarterly)
    {
        var newest = quarterly.OrderByDescending(q => q.Key).Take(QuartersInYear).ToList();
        if (newest.Count == 0)
        {
            return (null, null);
        }

        var latest = newest[0].Key;
        if (newest.Count < QuartersInYear)
        {
            return (null, latest);
        }

        var span = newest[0].Key.DayNumber - newest[^1].Key.DayNumber;
        return span is >= TtmWindowMinDays and <= TtmWindowMaxDays
            ? (newest.Sum(q => q.Value), latest)
            : (null, latest);
    }

    private static string? FirstServed(IReadOnlyList<string> ranked, Dictionary<DateOnly, Dictionary<string, decimal>> annual)
        => ranked.FirstOrDefault(s => annual.Values.Any(p => p.ContainsKey(s)));

    private static decimal? Line(Dictionary<string, decimal> period, string? name)
        => name is not null && period.TryGetValue(name, out var value) ? value : null;

    private static string? SeriesType(JsonElement series)
        => series.TryGetProperty("meta", out var meta) &&
           meta.TryGetProperty("type", out var types) &&
           types.ValueKind == JsonValueKind.Array &&
           types.GetArrayLength() > 0
            ? types[0].GetString()
            : null;

    private static IEnumerable<(DateOnly End, decimal Value, string Currency)> ReadPoints(JsonElement points, string expectedPeriodType)
    {
        foreach (var point in points.EnumerateArray())
        {
            if (point.ValueKind == JsonValueKind.Object &&
                point.TryGetProperty("asOfDate", out var asOf) &&
                DateOnly.TryParse(asOf.GetString(), CultureInfo.InvariantCulture, out var end) &&
                point.TryGetProperty("periodType", out var periodType) &&
                periodType.GetString() == expectedPeriodType &&
                point.TryGetProperty("reportedValue", out var reported) &&
                reported.TryGetProperty("raw", out var raw) &&
                raw.ValueKind == JsonValueKind.Number &&
                raw.TryGetDouble(out var value))
            {
                // Yahoo writes large amounts in scientific notation (-6.45E8); a double holds them exactly.
                yield return (end, (decimal)value, ReadCurrency(point));
            }
        }
    }

    private static string ReadCurrency(JsonElement point)
        => point.TryGetProperty("currencyCode", out var code) && code.ValueKind == JsonValueKind.String
            ? code.GetString()!.Trim()
            : string.Empty;

    public void Dispose() => cache.Dispose();
}
