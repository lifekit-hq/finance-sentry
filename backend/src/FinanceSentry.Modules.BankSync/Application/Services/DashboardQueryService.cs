namespace FinanceSentry.Modules.BankSync.Application.Services;

using FinanceSentry.Core.Headlines;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.BankSync.Domain.Repositories;

/// <summary>
/// Aggregated dashboard payload for a user: only what Home reads. The service computes every <c>…Usd</c>
/// figure in USD; the controller re-expresses them in the profile base currency and stamps
/// <see cref="BaseCurrency"/> (the field names keep their historical suffix).
/// <see cref="NetWorthHeadline"/> describes the total as a typed <see cref="Headline"/> record (quality,
/// reasons, as-of).
/// </summary>
public record DashboardData(
    decimal TotalNetWorthUsd,
    int AccountCount,
    IReadOnlyList<DashboardFlow> MonthlyFlow,
    DateTime? LastSyncTimestamp,
    IReadOnlyList<DashboardFlow>? WindowFlow = null,
    string BaseCurrency = "USD",
    Headline? NetWorthHeadline = null);

/// <summary>One calendar month's ("yyyy-MM") income and spending across every account currency.</summary>
public record DashboardFlow(string Month, decimal InflowUsd, decimal OutflowUsd);

/// <summary>
/// Composes all dashboard data in a single call.
/// </summary>
public interface IDashboardQueryService
{
    /// <summary>
    /// Returns the dashboard payload for the given user. <paramref name="months"/> sets the history
    /// of the month-bucketed money flow; point-in-time figures (net worth) are unaffected.
    /// <para>
    /// <paramref name="windowFrom"/> is the day-level window (1W, MTD, 1M, 3M, 1Y): it runs from
    /// that UTC calendar day, inclusive, through now, and fills
    /// <see cref="DashboardData.WindowFlow"/> with the flow for exactly those days, while
    /// <see cref="DashboardData.MonthlyFlow"/> stays the whole-month history. A date in the future
    /// clamps to today; one before the <paramref name="months"/> window's first day clamps to that
    /// day, as no earlier transactions are loaded.
    /// </para>
    /// </summary>
    Task<DashboardData> GetDashboardDataAsync(Guid userId, int months = 6, DateOnly? windowFrom = null, CancellationToken ct = default);
}

/// <inheritdoc />
public class DashboardQueryService(
    IAggregationService aggregation,
    IMoneyFlowStatisticsService moneyFlow,
    ICounterpartyClassificationService counterpartyClassification,
    ISyncJobRepository syncJobs,
    ICryptoHoldingsReader? cryptoHoldingsReader = null,
    IBrokerageHoldingsReader? brokerageHoldingsReader = null,
    TimeProvider? clock = null,
    IBookFiguresService? bookFigures = null) : IDashboardQueryService
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly IAggregationService _aggregation = aggregation ?? throw new ArgumentNullException(nameof(aggregation));
    private readonly IMoneyFlowStatisticsService _moneyFlow = moneyFlow ?? throw new ArgumentNullException(nameof(moneyFlow));
    private readonly ICounterpartyClassificationService _counterpartyClassification = counterpartyClassification ?? throw new ArgumentNullException(nameof(counterpartyClassification));
    private readonly ISyncJobRepository _syncJobs = syncJobs ?? throw new ArgumentNullException(nameof(syncJobs));
    private readonly ICryptoHoldingsReader? _cryptoHoldingsReader = cryptoHoldingsReader;
    private readonly IBrokerageHoldingsReader? _brokerageHoldingsReader = brokerageHoldingsReader;
    private readonly IBookFiguresService? _bookFigures = bookFigures;

    private const int MinMonths = 1;
    private const int MaxMonths = 120;

    /// <inheritdoc />
    public async Task<DashboardData> GetDashboardDataAsync(Guid userId, int months = 6, DateOnly? windowFrom = null, CancellationToken ct = default)
    {
        months = Math.Clamp(months, MinMonths, MaxMonths);
        var now = _clock.GetUtcNow().UtcDateTime;
        DateTime? dayFrom = windowFrom is { } day ? ClampDayWindowStart(day, months, now) : null;

        // Sequential — DbContext is scoped per request and not thread-safe.
        // Fan-out would require IDbContextFactory.
        var bankTotalUsd = await _aggregation.GetTotalNetWorthUsdAsync(userId, ct);
        var byType = await _aggregation.GetAccountCountByTypeAsync(userId, ct);
        // Counterparty classification runs ONCE per window, so cash flow (and therefore the savings
        // rate) reads one answer to which movements were family support, investment routing or transfers.
        var counterparties = await _counterpartyClassification.ClassifyForWindowAsync(userId, months, ct);
        var flow = await _moneyFlow.GetMonthlyFlowAsync(userId, counterparties, months, ct);

        // A day-level window needs its own classification and flow: counterparty movements are
        // bucketed per month, so the whole-month result above cannot be cut at a day.
        IReadOnlyList<DashboardFlow>? windowFlow = null;
        if (dayFrom is { } start)
        {
            var windowCounterparties = await _counterpartyClassification.ClassifyForWindowAsync(userId, months, start, ct);
            windowFlow = ByMonth(await _moneyFlow.GetWindowFlowAsync(userId, windowCounterparties, months, start, ct));
        }

        var lastSync = await _syncJobs.GetLatestSuccessfulByUserIdAsync(userId, ct);

        var cryptoHoldings = _cryptoHoldingsReader is not null
            ? await _cryptoHoldingsReader.GetHoldingsAsync(userId, ct)
            : [];
        var brokerageHoldings = _brokerageHoldingsReader is not null
            ? await _brokerageHoldingsReader.GetHoldingsAsync(userId, ct)
            : [];

        var cryptoTotalUsd = cryptoHoldings.Sum(h => h.UsdValue);
        var brokerageTotalUsd = brokerageHoldings.Sum(h => h.UsdValue);

        var cryptoConnections = cryptoHoldings.Select(h => h.Provider).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var brokerageConnections = brokerageHoldings.Select(h => h.Provider).Distinct(StringComparer.OrdinalIgnoreCase).Count();

        if (cryptoConnections > 0)
        {
            byType["crypto"] = cryptoConnections;
        }
        if (brokerageConnections > 0)
        {
            byType["brokerage"] = brokerageConnections;
        }

        var book = _bookFigures is not null ? await _bookFigures.ReadAsync(userId, ct) : null;

        // A source registered after the three original ones has no reader of its own here: it counts as the book read it.
        var otherSourcesUsd = book?.Sources
            .Where(s => !WealthSourceIds.Sleeves.Contains(s.SourceId))
            .Sum(s => s.Reading?.TotalValueUsd ?? 0m) ?? 0m;

        var accountCount = byType.Values.Sum();

        var totalUsd = bankTotalUsd + cryptoTotalUsd + brokerageTotalUsd + otherSourcesUsd;

        // The book's failed reads and conversions, plus any broker whose holdings are older than its cadence.
        var signals = (book is null ? HeadlineSignals.None : HeadlineSignals.FromBook(book))
            .Merge(new HeadlineSignals
            {
                StaleSources = [.. brokerageHoldings
                    .GroupBy(h => h.Provider, StringComparer.OrdinalIgnoreCase)
                    .Where(g => BrokerageFreshness.IsStale(g.Key, g.Max(h => h.SyncedAt), now))
                    .Select(g => g.Key.ToLowerInvariant())],
            });
        DateTime?[] inputTimes = [.. cryptoHoldings.Select(h => (DateTime?)h.SyncedAt), .. brokerageHoldings.Select(h => (DateTime?)h.SyncedAt), lastSync?.CompletedAt];
        DateTimeOffset? asOf = inputTimes.Min() is { } oldest ? new DateTimeOffset(DateTime.SpecifyKind(oldest, DateTimeKind.Utc)) : null;
        var today = DateOnly.FromDateTime(now);

        return new DashboardData(
            totalUsd,
            accountCount,
            ByMonth(flow),
            lastSync?.CompletedAt,
            windowFlow,
            NetWorthHeadline: HeadlineFactory.Value(totalUsd, HeadlineScope.Umbrella, today, signals, asOf));
    }

    private static List<DashboardFlow> ByMonth(IReadOnlyList<MonthlyFlow> flow) =>
        [.. flow
            .GroupBy(f => f.Month, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new DashboardFlow(g.Key, g.Sum(f => f.InflowUsd), g.Sum(f => f.OutflowUsd)))];

    // Midnight UTC of the requested day — the dashboard anchors every date in UTC — held
    // inside [first day of the loaded months window, today]: nothing earlier is fetched, and
    // a future start would be an empty window.
    private static DateTime ClampDayWindowStart(DateOnly day, int months, DateTime now)
    {
        var requested = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var today = now.Date;
        var earliest = MonthWindow.StartOfMonthsAgo(months, now);
        return new DateTime(Math.Clamp(requested.Ticks, earliest.Ticks, today.Ticks), DateTimeKind.Utc);
    }
}
