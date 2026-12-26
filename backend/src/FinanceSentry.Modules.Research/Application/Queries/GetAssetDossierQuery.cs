namespace FinanceSentry.Modules.Research.Application.Queries;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Application.Services.Fundamentals;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Dossier;
using FinanceSentry.Modules.Research.Domain.Ports;
using FinanceSentry.Modules.Research.Domain.Repositories;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

/// <summary>
/// Aggregate dossier for one symbol: reads all per-ticker data sources in turn (they share one
/// scoped DbContext) and composes the result. Each section degrades to null / empty on failure — never throws (feature 421).
/// </summary>
public sealed record GetAssetDossierQuery(Guid UserId, string Symbol, bool IncludeVerdicts = true) : IQuery<AssetDossierResult>;

public sealed class GetAssetDossierQueryHandler(
    IBookFiguresService bookFigures,
    IHoldingTaxLotsReader taxLotsReader,
    IAssetSignalReader signalReader,
    IQueryHandler<GetThesesQuery, IReadOnlyList<ThesisDto>> theses,
    IQueryHandler<GetValuationSnapshotQuery, ValuationSnapshotResult> valuation,
    IQueryHandler<GetAnalystActionsQuery, AnalystActionsResult> analystActions,
    IQueryHandler<GetNewsForTickerQuery, IReadOnlyList<NewsArticleDto>> news,
    IQueryHandler<GetEarningsCalendarQuery, IReadOnlyList<EarningsEventDto>> earnings,
    IPositionCapSource positionCap,
    IPriceHistoryService priceHistory,
    IFundamentalsService fundamentals,
    IAssetPriceTargetRepository priceTargets,
    IRecommendationRepository recommendations,
    PositionReturnsReader returnsReader,
    DisposalTaxContextReader disposalTax,
    ScorecardReader scorecards,
    ICoinSymbolReader coinSymbols,
    TimeProvider clock,
    ILogger<GetAssetDossierQueryHandler> logger,
    IOptions<NotableMoveOptions>? moveOptions = null)
    : IQueryHandler<GetAssetDossierQuery, AssetDossierResult>
{
    private const int NewsLimit = 10;
    private const int SignalLimit = 50;
    private const int MoveNewsLimit = 100;
    private const int MoveSignalLimit = 500;
    private const int AnalystActionLimit = 20;
    private const int AnalystActionDays = 90;
    private const int EarningsDays = 90;
    private const int FundamentalFactsPerConcept = 8;
    private const int PercentScale = 100;
    private const int Decimals = 1;

    public async Task<AssetDossierResult> Handle(GetAssetDossierQuery request, CancellationToken ct)
    {
        var symbol = request.Symbol.Trim().ToUpperInvariant();
        var userId = request.UserId;
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var failed = new List<string>();

        // Read the sources one after another: the theses, valuation, analyst and news handlers share this
        // request's one scoped ResearchDbContext, which allows a single operation at a time. Each read is wrapped
        // so one failure cannot 500 the rest.
        var book = await Safe(failed, "book figures", () => bookFigures.ReadAsync(userId, ct));
        var coins = await Safe(failed, "coin symbols", () => coinSymbols.ReadAsync(userId, ct));
        var priceProxies = await Safe(failed, "price stand-ins", () => coinSymbols.ReadPriceProxiesAsync(userId, ct));
        var quoteSymbols = SubjectQuoteSymbols.WithHeldCoins(coins, book, priceProxies);
        var isCoin = quoteSymbols.IsCoin(symbol);
        var allTheses = await Safe(failed, "theses", () => theses.Handle(new GetThesesQuery(userId), ct));

        // A coin has no company valuation, and the listed security sharing its symbol is not read. The not-applicable
        // marker is what the page keys its crypto layout on when the coin is no longer held.
        var valuationResult = isCoin
            ? ValuationSnapshotResult.ForNonEquity(symbol)
            : await Safe(failed, "valuation", () => valuation.Handle(new GetValuationSnapshotQuery(symbol, null), ct));
        var newsResult = await Safe(failed, "news", () => news.Handle(new GetNewsForTickerQuery(symbol, null, NewsLimit), ct));
        var earningsResult = await Safe(failed, "earnings calendar", () => earnings.Handle(
            new GetEarningsCalendarQuery([symbol], null, today, today.AddDays(EarningsDays), EarningsEventType.Earnings), ct));
        var signalResult = await Safe(failed, "signals", () => signalReader.GetRecentAsync(symbol, SignalLimit, ct));
        var capFraction = await Safe(failed, "position cap", () => positionCap.GetMaxPositionWeightAsync(userId, ct));
        var userTarget = await Safe(failed, "price target", () => priceTargets.GetAsync(userId, symbol, ct));
        var pending = request.IncludeVerdicts
            ? await Safe(failed, "pending recommendation", () => recommendations.FindPendingAsync(userId, symbol, ct))
            : null;

        var bookPosition = book?.Positions.FirstOrDefault(
            p => p.Symbol.Equals(symbol, StringComparison.OrdinalIgnoreCase));
        var isCrypto = isCoin || valuationResult?.NotApplicable == true;
        valuationResult = InMajorUnits(valuationResult);

        // Crypto has no analyst coverage or company fundamentals, so neither source is read.
        var analystResult = isCrypto
            ? null
            : await Safe(failed, "analyst actions", () => analystActions.Handle(
                new GetAnalystActionsQuery(symbol, today.AddDays(-AnalystActionDays), null, AnalystActionLimit), ct));

        var yearHistory = await Safe(failed, "price history", () => priceHistory.GetAsync(
            quoteSymbols.For(symbol), ChartRange.OneYear, ct)) ?? PriceHistory.Empty;
        var benchmarkHistory = await Safe(failed, "benchmark history", () => priceHistory.GetAsync(DossierTickers.Benchmark, ChartRange.OneYear, ct))
            ?? PriceHistory.Empty;
        var facts = isCrypto
            ? null
            : (await Safe(failed, "fundamentals", () => fundamentals.GetFundamentalsAsync(symbol, FundamentalFactsPerConcept, ct)))?.Facts;

        // The verdict reads the valuation and fundamentals already fetched above (spec 726 US2).
        var scorecardValuation = isCrypto
            ? ScorecardValuationAxis.NotApplicableAxis
            : ScorecardValuationAxis.From(valuationResult);
        var scorecard = request.IncludeVerdicts
            ? await Safe(failed, "scorecard", () => scorecards.ReadAsync(
                symbol, scorecardValuation, facts, ct, valuationResult?.Sector, valuationResult?.Industry,
                valuationResult?.PeerSet?.Peers.Select(p => p.ForwardPe).ToList(),
                lookThrough: !isCoin))
            : null;
        var scorecardGap = ScorecardGapFor(request.IncludeVerdicts, scorecard is not null);

        var capPercent = capFraction is decimal cap ? Math.Round(cap * PercentScale, 2) : (decimal?)null;

        // Position section: find symbol in the book, then fetch tax lots and the return decomposition.
        var position = await BuildPositionSectionAsync(userId, symbol, book, bookPosition, capPercent, failed, ct);

        // Thesis: first matching ticker (user-scoped, case-insensitive).
        var thesis = allTheses?
            .FirstOrDefault(t => t.Ticker.Equals(symbol, StringComparison.OrdinalIgnoreCase));

        // Analysts: null when not in universe or no actions found.
        var analysts = BuildAnalystsSection(analystResult);

        // Valuation: null when the query failed; keep the result even when NotApplicable so UI
        // can distinguish "no data" from "not applicable for crypto".
        // (Null = source failure; non-null with NotApplicable = crypto.)

        var performance = PerformanceMath.Build(
            yearHistory.Closes.Select(c => (c.Date, c.Close)).ToList(),
            benchmarkHistory.Closes.Select(c => c.Close).ToList(),
            yearHistory.Currency);

        var notableMoves = await BuildNotableMovesAsync(symbol, yearHistory, today, failed, ct);

        var checks = DossierChecksBuilder.Build(BuildCheckInputs(
            isCrypto, analysts, valuationResult, facts, yearHistory, performance, position, capPercent, thesis));

        return new AssetDossierResult(
            Symbol: symbol,
            Position: position,
            Thesis: thesis,
            Valuation: valuationResult,
            Analysts: analysts,
            RecentNews: newsResult ?? [],
            NextEarnings: earningsResult?
                .Where(e => e.EventDate >= today)
                .OrderBy(e => e.EventDate)
                .FirstOrDefault(),
            RadarSignals: signalResult ?? [],
            GeneratedAt: now,
            Performance: yearHistory.Closes.Count > 0 ? performance : null,
            Checks: checks,
            UserTarget: userTarget is null
                ? null
                : new DossierUserTarget(userTarget.TargetPrice, userTarget.Currency, userTarget.UpdatedAt),
            PendingRecommendation: pending is null ? null : RecommendationDto.From(pending, quoteSymbols),
            Scorecard: scorecard,
            NotableMoves: notableMoves,
            ScorecardGap: scorecardGap,
            FailedSections: failed.Distinct().ToList());
    }

    /// <summary>
    /// Why the dossier carries no scorecard (issue #1414), null when it does: the caller is not the owner, or the read
    /// threw and may succeed on retry. A name the verdict does not score still returns a NotScored scorecard, so a
    /// missing scorecard is never an outside-universe signal.
    /// </summary>
    public static string? ScorecardGapFor(bool includeVerdicts, bool hasScorecard)
    {
        if (!includeVerdicts)
        {
            return ScorecardGapReason.NoRole;
        }

        if (hasScorecard)
        {
            return null;
        }

        return ScorecardGapReason.Unreadable;
    }

    /// <summary>
    /// "Why is it moving" (#1218): the days in the visible window whose return reached the threshold, each joined to
    /// the news and Radar signals near it. Both are read by date range (one news read per move, one signal read for the
    /// whole window), and only when a move exists, so the dossier's newest-first capped lists cannot hide an older move's items.
    /// Null when there is no price history to measure; News and Radar are readable by every caller, so this is not gated.
    /// </summary>
    private async Task<DossierNotableMoves?> BuildNotableMovesAsync(
        string symbol, PriceHistory history, DateOnly today, List<string> failed, CancellationToken ct)
    {
        if (history.Closes.Count == 0)
        {
            return null;
        }

        var options = moveOptions?.Value ?? new NotableMoveOptions();
        var closes = history.Closes.Select(c => (c.Date, c.Close)).ToList();
        var windowStart = today.AddDays(-options.VisibleDays);
        var moves = NotableMoveLinker.FindMoves(closes, windowStart, options.ThresholdPct);
        if (moves.Count == 0)
        {
            return new DossierNotableMoves(options.ThresholdPct, options.WindowDays, options.VisibleDays, []);
        }

        var signalsSince = windowStart.AddDays(-options.WindowDays);
        var windowSignals = await Safe(failed, "move signals", () => signalReader.GetSinceAsync(symbol, signalsSince, MoveSignalLimit, ct)) ?? [];

        // One bounded read per move, so a heavily covered ticker's newest articles cannot crowd out an older move's.
        var windowNews = new List<NewsArticleDto>();
        foreach (var (day, _) in moves)
        {
            var rangeStart = new DateTimeOffset(day.AddDays(-options.WindowDays).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var rangeEnd = new DateTimeOffset(day.AddDays(options.WindowDays + 1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            windowNews.AddRange(
                await Safe(failed, "move news", () => news.Handle(new GetNewsForTickerQuery(symbol, rangeStart, MoveNewsLimit, rangeEnd), ct)) ?? []);
        }

        return NotableMoveLinker.Build(
            symbol, closes, windowNews.DistinctBy(n => n.Id).ToList(), windowSignals, windowStart,
            options.ThresholdPct, options.WindowDays, options.VisibleDays, options.MaxLinksPerMove);
    }

    private async Task<DossierPositionSection?> BuildPositionSectionAsync(
        Guid userId, string symbol, BookFigures? book, BookFigurePosition? pos, decimal? capPercent, List<string> failed,
        CancellationToken ct)
    {
        if (book is null || pos is null)
        {
            return null;
        }

        var unrealizedPnl = pos.CostBasisUsd is decimal cb ? pos.UsdValue - cb : (decimal?)null;
        var unrealizedPct = pos.CostBasisUsd is decimal cb2 && cb2 > 0m
            ? Math.Round((pos.UsdValue - cb2) / cb2 * 100m, 2)
            : (decimal?)null;

        var shareOfBook = book.TotalValueUsd > 0m
            ? Math.Round(pos.UsdValue / book.TotalValueUsd * 100m, 2)
            : (decimal?)null;

        // Tax lots are only available for brokerage (IBKR) positions.
        IReadOnlyList<DossierTaxLotEntry> taxLots = [];
        if (pos.Provider.Equals("ibkr", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                taxLots = await taxLotsReader.GetForSymbolAsync(userId, symbol, ct) ?? [];
            }
            catch (Exception ex)
            {
                // degrade gracefully — tax lot detail is best-effort
                logger.LogWarning(ex, "Asset dossier section {Section} failed and was left empty", "tax lots");
                failed.Add("tax lots");
            }
        }

        var reading = await Safe(failed, "position returns", () => returnsReader.ReadAsync(userId, pos, ct));
        var disposal = reading is null
            ? null
            : await Safe(failed, "disposal tax", () => disposalTax.ReadAsync(userId, pos, reading, ct));

        return new DossierPositionSection(
            Provider: pos.Provider,
            AssetClass: pos.AssetClass,
            Quantity: pos.Quantity,
            CurrentValueUsd: pos.UsdValue,
            CostBasisUsd: pos.CostBasisUsd,
            UnrealizedPnlUsd: unrealizedPnl,
            UnrealizedPnlPercent: unrealizedPct,
            TaxLots: taxLots,
            ShareOfBookPercent: shareOfBook,
            PositionCapPercent: capPercent,
            Returns: reading?.Returns,
            DisposalTax: disposal);
    }

    private static DossierCheckInputs BuildCheckInputs(
        bool isCrypto,
        DossierAnalystsSection? analysts,
        ValuationSnapshotResult? valuation,
        IReadOnlyList<FundamentalFact>? facts,
        PriceHistory yearHistory,
        DossierPerformance performance,
        DossierPositionSection? position,
        decimal? capPercent,
        ThesisDto? thesis)
    {
        var latestTrend = analysts?.Trends.OrderByDescending(t => t.Period).FirstOrDefault();
        var totalRatings = latestTrend is null
            ? (int?)null
            : latestTrend.StrongBuy + latestTrend.Buy + latestTrend.Hold + latestTrend.Sell + latestTrend.StrongSell;

        decimal? revenueYoy = null;
        decimal? epsYoy = null;
        if (facts is { Count: > 0 })
        {
            // Same basis as the fundamentals scorer: quarterly when the filer has quarterly facts, else annual.
            var periodType = facts.Any(f => FundamentalMath.MatchesPeriodType(f, ThesisPeriodType.Quarter))
                ? ThesisPeriodType.Quarter
                : ThesisPeriodType.Annual;
            revenueYoy = AsPercent(PositiveBaseYoy(
                facts, FundamentalMath.YoyConceptByMetric[ThesisMetric.RevenueYoy], periodType));
            epsYoy = AsPercent(PositiveBaseYoy(
                facts, FundamentalMath.YoyConceptByMetric[ThesisMetric.EpsYoy], periodType));
        }

        return new DossierCheckInputs(
            IsCrypto: isCrypto,
            BuyRatings: latestTrend is null ? null : latestTrend.StrongBuy + latestTrend.Buy,
            TotalRatings: totalRatings,
            ImpliedUpsidePct: valuation?.ImpliedUpsidePct,
            RevenueYoyPct: revenueYoy,
            EpsYoyPct: epsYoy,
            TrailingPe: valuation?.Metrics.TrailingPe.Value,
            TrailingPeFiveYearAvg: valuation?.Metrics.TrailingPe.FiveYearAvg,
            ForwardPe: valuation?.Metrics.ForwardPe.Value,
            PeerForwardPes: valuation?.PeerSet?.Peers.Select(p => p.ForwardPe).OfType<decimal>().ToList() ?? [],
            YearCloses: yearHistory.Closes.Select(c => c.Close).ToList(),
            YearChangePct: performance.YearChangePct,
            BenchmarkYearChangePct: performance.BenchmarkYearChangePct,
            IsHeld: position is not null,
            ShareOfBookPercent: position?.ShareOfBookPercent,
            PositionCapPercent: capPercent,
            HasThesis: thesis is not null,
            ThesisBroken: thesis?.BrokenAt is not null);
    }

    /// <summary>
    /// Latest year-over-year change of a concept, or null when the same period a year earlier is missing or not
    /// positive (<see cref="FundamentalMath.PositiveBaseYoy(decimal, decimal)"/>), so a check shows "no comparable
    /// filing" rather than a wrong figure.
    /// </summary>
    public static decimal? PositiveBaseYoy(
        IReadOnlyList<FundamentalFact> facts, string concept, ThesisPeriodType periodType)
    {
        var periods = FundamentalMath.SelectReportedPeriods(facts, concept, periodType);
        if (periods.Count == 0)
        {
            return null;
        }

        var prior = FundamentalMath.PriorYearFact(periods[0], periods);
        return prior is null ? null : FundamentalMath.PositiveBaseYoy(periods[0].Value, prior.Value);
    }

    private static ValuationSnapshotResult? InMajorUnits(ValuationSnapshotResult? valuation)
    {
        if (valuation is null)
        {
            return null;
        }

        var (currency, divisor) = MinorUnitCurrency.Normalize(valuation.Currency);
        return valuation with
        {
            Price = valuation.Price / divisor,
            ConsensusTarget = valuation.ConsensusTarget / divisor,
            TargetLow = valuation.TargetLow / divisor,
            TargetHigh = valuation.TargetHigh / divisor,
            Currency = currency,
        };
    }

    private static decimal? AsPercent(decimal? fraction)
        => fraction is decimal f ? Math.Round(f * PercentScale, Decimals) : null;

    private static DossierAnalystsSection? BuildAnalystsSection(AnalystActionsResult? result)
    {
        if (result is null)
        {
            return null;
        }

        // notInUniverse with no actions = no coverage; return null so the UI hides the section.
        if (result.Coverage == "notInUniverse" && result.Actions.Count == 0)
        {
            return null;
        }

        return new DossierAnalystsSection(
            RecentActions: result.Actions,
            Trends: result.RecommendationTrends ?? [],
            Coverage: result.Coverage);
    }

    /// <summary>
    /// Executes <paramref name="fn"/>, returning null on any exception after logging a warning that names the
    /// failed <paramref name="section"/> and adding it to <paramref name="failed"/>: a section that comes back empty must be
    /// traceable to its cause, and the verdict-coverage audit (#1273) reads that list.
    /// </summary>
    private async Task<T?> Safe<T>(List<string> failed, string section, Func<Task<T>> fn)
    {
        try
        {
            return await fn();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Asset dossier section {Section} failed and was left empty", section);
            failed.Add(section);
            return default;
        }
    }
}
