namespace FinanceSentry.Modules.Research;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Application.Services.Catalyst;
using FinanceSentry.Modules.Research.Application.Services.Coverage;
using FinanceSentry.Modules.Research.Application.Services.Etf;
using FinanceSentry.Modules.Research.Application.Services.Fundamentals;
using FinanceSentry.Modules.Research.Application.Services.ReferenceUniverse;
using FinanceSentry.Modules.Research.Application.Services.Screens;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Ports;
using FinanceSentry.Modules.Research.Domain.Repositories;
using FinanceSentry.Modules.Research.Infrastructure.Jobs;
using FinanceSentry.Modules.Research.Infrastructure.Persistence;
using FinanceSentry.Modules.Research.Infrastructure.Services;
using FinanceSentry.Modules.Research.Infrastructure.Sources;
using FinanceSentry.Modules.Research.Infrastructure.Sources.Catalyst;
using FinanceSentry.Modules.Research.Infrastructure.Sources.ReferenceUniverse;
using FinanceSentry.Modules.Research.Infrastructure.Persistence.Repositories;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using FinanceSentry.Infrastructure.Persistence;
using FinanceSentry.Infrastructure.Http;

public static class ResearchModule
{
    internal sealed class ModuleRegistrar : IModuleRegistrar
    {
        public void Register(IServiceCollection services, IConfiguration config)
            => services.AddResearchModule(config);
    }

    private sealed class JobRegistrar : IJobRegistrar
    {
        public void RegisterJobs(IServiceProvider sp)
        {
            var mgr = sp.GetRequiredService<IRecurringJobManager>();

            mgr.AddOrUpdate<NewsIngestionJob>(
                "research-news-tickers",
                job => job.IngestTickersAsync(CancellationToken.None),
                "*/30 * * * *");

            mgr.AddOrUpdate<NewsIngestionJob>(
                "research-news-fed",
                job => job.IngestFedAsync(CancellationToken.None),
                "0 */6 * * *");

            // Re-probe auto-retired sources 4×/day (spec 047) — retirement is otherwise permanent,
            // since the ingestion sweep only walks enabled sources. Offset off the hour so it does not
            // start in the same minute as the */30 sweep.
            mgr.AddOrUpdate<NewsSourceRecoveryJob>(
                "research-news-source-recovery",
                job => job.ExecuteAsync(CancellationToken.None),
                "20 */6 * * *");

            // Daily reconcile of the macro calendar against the publishers' schedule (#1091).
            mgr.AddOrUpdate<MacroCalendarSeedJob>(
                "research-macro-seed",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily(3));

            // Fire-once macro lookahead and release alerts (#1091), hourly at :05 so a release on the half hour
            // (08:30 ET) reacts within the hour.
            mgr.AddOrUpdate<MacroEventAlertJob>(
                MacroEventAlertJob.RecurringJobId,
                job => job.ExecuteAsync(CancellationToken.None),
                "5 * * * *");

            // Seed market-wide default feeds + TrendForce→DRAM page source (feature 030). Idempotent.
            mgr.AddOrUpdate<NewsSourceSeedJob>(
                "research-news-sources-seed",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily(2));

            mgr.AddOrUpdate<ThesisMonitorJob>(
                "thesis-monitor",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily());

            mgr.AddOrUpdate<ThesisTrackRecordSnapshotJob>(
                "thesis-track-record-snapshot",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Weekly());

            // Weekly reference-universe refresh (S&P 500, Nasdaq-100, FinanceDatabase sectors/industries, themes),
            // Sunday 04:00 UTC - after FinanceDatabase's own Sunday update. A failed dataset fails the job.
            mgr.AddOrUpdate<ReferenceUniverseRefreshJob>(
                ReferenceUniverseRefreshJob.RecurringJobId,
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Weekly(DayOfWeek.Sunday, 4));

            // Coverage universe evaluation (discovery funnel stage 1): after the 00:00 candidate expiry and scan it reads.
            var coverageOptions = sp.GetRequiredService<IOptions<CoverageOptions>>().Value;
            mgr.AddOrUpdate<CoverageEvaluationJob>(
                CoverageEvaluationJob.RecurringJobId,
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily(coverageOptions.EvaluationHourUtc, coverageOptions.EvaluationMinuteUtc));

            // Stage 6 research memos on coverage entrants: after the evaluation whose adds it writes up. Capped per
            // day and per week, and Coverage:MemoMode=Off makes it a no-op.
            mgr.AddOrUpdate<CoverageMemoJob>(
                CoverageMemoJob.RecurringJobId,
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily(coverageOptions.MemoHourUtc, coverageOptions.MemoMinuteUtc));

            // Discovery-funnel screens (stage 5): fundamentals, relative strength and dated catalyst over the reference
            // universe nominate into the candidate path before the 00:00 scan; the 01:10 coverage evaluation reads them.
            var screenOptions = sp.GetRequiredService<IOptions<ScreenOptions>>().Value;
            mgr.AddOrUpdate<ScreenNominationJob>(
                ScreenNominationJob.RecurringJobId,
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily(screenOptions.RunHourUtc, screenOptions.RunMinuteUtc));

            // Catalyst detection (discovery funnel stage 7): GDELT attention first, then the 8-K scan whose nominations the
            // 01:10 coverage evaluation reads. Both have an off-switch in the Catalyst section.
            var catalystOptions = sp.GetRequiredService<IOptions<CatalystOptions>>().Value;
            mgr.AddOrUpdate<ThemeAttentionRefreshJob>(
                ThemeAttentionRefreshJob.RecurringJobId,
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily(catalystOptions.AttentionHourUtc, catalystOptions.AttentionMinuteUtc));
            mgr.AddOrUpdate<CatalystDetectionJob>(
                CatalystDetectionJob.RecurringJobId,
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily(catalystOptions.ScanHourUtc, catalystOptions.ScanMinuteUtc));

            mgr.AddOrUpdate<CandidateExpiryJob>(
                "opportunity-candidate-expiry",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily());

            var opportunity = sp.GetRequiredService<IOptions<OpportunityOptions>>().Value;
            mgr.AddOrUpdate<OpportunityScanJob>(
                "opportunity-scan",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily(opportunity.ScanHourUtc));

            // Nightly analyst-actions ingestion (feature 030), 01:00 UTC — after opportunity-scan (00:00).
            mgr.AddOrUpdate<AnalystActionsIngestionJob>(
                "analyst-actions-ingestion",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily(1));

            // Analyst rating-change alerts (#825 pick 6), 01:30 UTC - after the 01:00 ingestion they read.
            mgr.AddOrUpdate<AnalystRatingChangeAlertJob>(
                AnalystRatingChangeAlertJob.RecurringJobId,
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily(1, 30));

            // Research retrieval indexing (feature 036), offset 15 min from the */30 news ingestion
            // so freshly ingested articles are chunked/embedded shortly after they land.
            mgr.AddOrUpdate<ResearchIndexingJob>(
                "research-retrieval-indexing",
                job => job.ExecuteAsync(CancellationToken.None),
                "15,45 * * * *");

            // Rebalance proposals (feature 432): after PortfolioScanner (02:00) and Research macro (03:00).
            mgr.AddOrUpdate<ActionTicketsGeneratorJob>(
                "action-tickets-generator",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily(4));

            // Decision loop (#1069): the rule sweep runs after the policy review (05:00) so it reads the same book;
            // expiry and outcome scoring follow. All three are silent - they only fill or settle the Decisions queue.
            mgr.AddOrUpdate<RecommendationTriggerJob>(
                "recommendation-triggers",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily(5, 30));

            mgr.AddOrUpdate<RecommendationExpiryJob>(
                "recommendation-expiry",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily(5, 15));

            // Thesis revisions proposed by Ledger and left undecided past their expiry; the rows stay.
            mgr.AddOrUpdate<ThesisRevisionExpiryJob>(
                "thesis-revision-expiry",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily(5, 20));

            mgr.AddOrUpdate<RecommendationOutcomeJob>(
                "recommendation-outcomes",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily(22));

            // Scheduled policy review (#696): a daily sweep after the action tickets (04:00); each
            // user's review opens only when their policy statement's recorded cadence makes it due.
            mgr.AddOrUpdate<PolicyReviewJob>(
                "policy-review",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily(5));

            // Earnings-ahead detector (ledger-heartbeat T3), 06:00 UTC.
            mgr.AddOrUpdate<EarningsAheadJob>(
                EarningsAheadJob.RecurringJobId,
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily(6));

            // Thesis-review triggers for dates that have passed: earnings (the counterpart of earnings-ahead) and
            // thesis catalysts. Daily, after earnings-ahead has settled its own resolves.
            mgr.AddOrUpdate<EarningsPassedJob>(
                EarningsPassedJob.RecurringJobId,
                job => job.ExecuteAsync(CancellationToken.None),
                "30 6 * * *");
            mgr.AddOrUpdate<CatalystPassedJob>(
                CatalystPassedJob.RecurringJobId,
                job => job.ExecuteAsync(CancellationToken.None),
                "35 6 * * *");

            // Filing-landed detector (ledger-heartbeat T2), hourly.
            mgr.AddOrUpdate<FilingWatchJob>(
                FilingWatchJob.RecurringJobId,
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Hourly());

            // Zero-fire monitor over both look-ahead detectors (#698), 07:00 UTC after earnings-ahead.
            mgr.AddOrUpdate<LookaheadSilenceMonitorJob>(
                "lookahead-silence-monitor",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily(7));

            // News-cluster detector (ledger-heartbeat N1), every 30 min offset 5 min after the
            // */30 news ingestion sweep so a freshly ingested batch is visible to this run.
            mgr.AddOrUpdate<NewsMaterialityJob>(
                "news-materiality",
                job => job.ExecuteAsync(CancellationToken.None),
                "5,35 * * * *");

            // Geopolitics/policy Google News RSS source registration per thesis (ledger-heartbeat
            // N2), daily — well ahead of the news-sources-seed job (02:00) and news-materiality.
            mgr.AddOrUpdate<GeopoliticsSourceSeedJob>(
                "research-geopolitics-source-seed",
                job => job.ExecuteAsync(CancellationToken.None),
                "30 1 * * *");

            // Thesis-source staleness (text-no-longer-matches half; the orphaned half runs
            // synchronously in DeleteThesisCommandHandler): daily, after the seed job so a thesis
            // edited today doesn't get retired and re-registered in the same run.
            mgr.AddOrUpdate<ThesisSourceRetirementJob>(
                "research-thesis-source-retirement",
                job => job.ExecuteAsync(CancellationToken.None),
                "45 1 * * *");

            // Intraday-move detector (ledger-heartbeat P1), every 15 minutes around the clock — the
            // job itself gates each equity to the NYSE regular session; crypto is evaluated on every tick.
            mgr.AddOrUpdate<IntradayMoveSentinelJob>(
                "intraday-move-sentinel",
                job => job.ExecuteAsync(CancellationToken.None),
                "*/15 * * * *");
        }
    }

    /// <summary>
    /// ETF top holdings for the look-through verdict (issue #1324): Yahoo <c>topHoldings</c> on the valuation client, the
    /// issuer's holdings CSV from <c>FundHoldings:IssuerFiles</c> as the fallback, cached for a day. The Yahoo provider
    /// keeps its crumb, so it is a singleton.
    /// </summary>
    private static void AddFundHoldings(IServiceCollection services, IConfiguration config)
    {
        services.Configure<FundHoldingsOptions>(config.GetSection(FundHoldingsOptions.SectionName));
        var issuerTimeout = TimeSpan.FromSeconds(15);
        services.AddHttpClient(IssuerFundHoldingsProvider.HttpClientName, client =>
        {
            client.Timeout = issuerTimeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
        })
            .AddProviderResilience(issuerTimeout)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AutomaticDecompression = System.Net.DecompressionMethods.All,
            });

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<YahooFundHoldingsProvider>();
        services.AddSingleton<IssuerFundHoldingsProvider>();
        services.AddSingleton<IFundHoldingsSource>(sp => new FundHoldingsSource(
            sp.GetRequiredService<YahooFundHoldingsProvider>(),
            sp.GetRequiredService<IssuerFundHoldingsProvider>(),
            sp.GetRequiredService<TimeProvider>()));
    }

    /// <summary>
    /// The fundamentals provider chain (#837): every <see cref="IFundamentalsSource"/> plus the
    /// <see cref="IFundamentalsService"/> readers use, ordered by <c>Fundamentals:SourceOrder</c>.
    /// Needs <see cref="ISecEdgarService"/> and a <see cref="TimeProvider"/> registered. A new source is
    /// one more <see cref="IFundamentalsSource"/> registration here and a name in the order.
    /// </summary>
    public static IServiceCollection AddFundamentalsChain(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<FundamentalsOptions>(config.GetSection(FundamentalsOptions.SectionName));

        // Key-less, no crumb or cookie for the timeseries endpoint; the plain app UA is accepted.
        var yahooFundamentalsTimeout = TimeSpan.FromSeconds(12);
        services.AddHttpClient(YahooFundamentalsSource.HttpClientName, client =>
        {
            client.Timeout = yahooFundamentalsTimeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (compatible; FinanceSentry/1.0; +https://finance-sentry.local)");
        })
            .AddProviderResilience(yahooFundamentalsTimeout)
        .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.All,
        });

        // Singletons: each source keeps its own per-ticker cache across requests and jobs.
        services.AddSingleton<IFundamentalsSource>(sp => new SecEdgarFundamentalsSource(
            sp.GetRequiredService<ISecEdgarService>(), FundamentalFact.UsGaapTaxonomy));
        services.AddSingleton<IFundamentalsSource>(sp => new SecEdgarFundamentalsSource(
            sp.GetRequiredService<ISecEdgarService>(), FundamentalFact.IfrsTaxonomy));
        services.AddSingleton<IFundamentalsSource, YahooFundamentalsSource>();
        services.AddSingleton<IFundamentalsService, FundamentalsChainService>();

        // The DCF's statement history (#1269): the same key-less Yahoo timeseries endpoint and HTTP client, asked
        // for the income-statement and cash-flow lines the chain does not carry.
        services.Configure<ValuationOptions>(config.GetSection(ValuationOptions.SectionName));
        services.AddSingleton<IDcfInputsSource, YahooDcfInputsSource>();
        return services;
    }

    public static IServiceCollection AddResearchModule(
        this IServiceCollection services, IConfiguration config)
    {
        services.AddUpdatedAtStamping();
        services.AddDbContext<ResearchDbContext>(
            (sp, o) => o.UseNpgsql(
                config.GetConnectionString("Default")!,
                b => b.MigrationsHistoryTable("__ef_migrations_history_research", "public")).UseUpdatedAtStamping(sp));
        services.AddScoped<IUserDataEraser, ResearchUserDataEraser>();
        services.AddScoped<IUserDataExporter, ResearchUserDataExporter>();

        services.AddScoped<IWatchlistRepository, WatchlistRepository>();
        services.AddScoped<IWatchlistReader, WatchlistReader>();
        services.AddScoped<IThesisRepository, ThesisRepository>();
        services.AddScoped<IBrokenThesisReader, BrokenThesisReader>();
        services.AddScoped<IThesisTickerReader, ThesisTickerReader>();

        // #673: published read ports - the Integration adapters reach Research only through these.
        services.AddScoped<IEarningsCalendarReader, EarningsCalendarReader>();
        services.AddScoped<IDividendYieldReader, DividendYieldReader>();
        services.AddScoped<IMacroCalendarReader, MacroCalendarReader>();
        services.AddScoped<IEdgarFilingReader, EdgarFilingReader>();
        services.AddScoped<IActiveThesisCatalystReader, ActiveThesisCatalystReader>();
        services.AddScoped<IIpsAllocationReader, IpsAllocationReader>();
        services.AddScoped<IIpsExclusionsReader, IpsExclusionsReader>();
        services.AddScoped<IScorecardSnapshotReader, ScorecardSnapshotReader>();
        services.AddScoped<IRiskToleranceReader, RiskToleranceReader>();
        services.AddScoped<IGoalsReader, GoalsReader>();
        services.AddScoped<IRiskProfileReader, RiskProfileReader>();
        services.AddScoped<IDisposalTaxSummaryReader, DisposalTaxSummaryReader>();
        services.AddScoped<IAllocationDriftReader, AllocationDriftReader>();
        services.AddScoped<ITrackRecordReader, TrackRecordReader>();
        services.AddScoped<ILedgerScoreboardReader, LedgerScoreboardReader>();

        services.AddScoped<IQuoteCacheRepository, QuoteCacheRepository>();
        services.AddScoped<INewsRepository, NewsRepository>();
        services.AddScoped<IMacroCalendarRepository, MacroCalendarRepository>();
        services.AddScoped<IIpsRepository, IpsRepository>();
        services.AddScoped<IPolicyReviewRepository, PolicyReviewRepository>();
        services.AddScoped<IThesisEventRepository, ThesisEventRepository>();
        services.AddScoped<IBenchmarkRelativeRecordRepository, BenchmarkRelativeRecordRepository>();
        services.AddScoped<ICandidateRepository, CandidateRepository>();
        services.AddScoped<IRecommendationRepository, RecommendationRepository>();
        services.AddScoped<IThesisRevisionRepository, ThesisRevisionRepository>();
        services.AddScoped<IThesisEvidenceLinkResolver, ThesisEvidenceLinkResolver>();
        services.AddScoped<RecommendationPositionReader>();
        services.AddScoped<RecommendationWriter>();
        services.AddScoped<ICandidateScoreRepository, CandidateScoreRepository>();
        services.AddScoped<IAnalystActionRepository, AnalystActionRepository>();
        services.AddScoped<IAnalystUniverseRepository, AnalystUniverseRepository>();
        services.AddScoped<INewsSourceRepository, NewsSourceRepository>();
        services.AddScoped<IMaterialityTermRepository, MaterialityTermRepository>();
        services.AddScoped<IValuationSnapshotRepository, ValuationSnapshotRepository>();
        services.AddScoped<IRecommendationTrendRepository, RecommendationTrendRepository>();
        services.AddScoped<IResearchDocumentRepository, ResearchDocumentRepository>();
        services.AddScoped<IResearchRetrievalRepository, ResearchRetrievalRepository>();
        services.AddScoped<IAssetLedgerReadRepository, AssetLedgerReadRepository>();
        services.AddScoped<IAssetPriceTargetRepository, AssetPriceTargetRepository>();
        services.Configure<OpportunityOptions>(config.GetSection(OpportunityOptions.SectionName));
        services.Configure<VerdictOptions>(config.GetSection(VerdictOptions.SectionName));
        services.Configure<NotableMoveOptions>(config.GetSection(NotableMoveOptions.SectionName));
        services.AddScoped<ScorecardReader>();
        services.AddScoped<PeerForwardPeReader>();
        services.AddScoped<ScorecardValuationReader>();
        services.AddScoped<EtfLookThroughReader>();
        AddFundHoldings(services, config);
        services.Configure<ResearchRetrievalOptions>(config.GetSection(ResearchRetrievalOptions.SectionName));
        services.Configure<AnalystSourcesOptions>(config.GetSection(AnalystSourcesOptions.SectionName));

        // Finnhub structured provider (feature 037) — documented REST+JSON, keyed via header only
        // (never the token query param: keys must not appear in URLs/logs). BaseAddress needs the
        // trailing slash so relative "stock/recommendation" resolves under /api/v1.
        var analystSources = config.GetSection(AnalystSourcesOptions.SectionName)
            .Get<AnalystSourcesOptions>() ?? new AnalystSourcesOptions();
        var finnhubTimeout = TimeSpan.FromSeconds(30);
        var finnhubRetryDelay = TimeSpan.FromSeconds(5);
        services.AddHttpClient(FinnhubRecommendationTrendsService.HttpClientName, client =>
        {
            client.BaseAddress = new Uri(analystSources.Finnhub.BaseUrl.TrimEnd('/') + "/");
            client.Timeout = finnhubTimeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (compatible; FinanceSentry/1.0; +https://finance-sentry.local)");
            if (!string.IsNullOrWhiteSpace(analystSources.Finnhub.ApiKey))
            {
                client.DefaultRequestHeaders.Add("X-Finnhub-Token", analystSources.Finnhub.ApiKey);
            }
        })
            .AddProviderResilience(finnhubTimeout, maxRetries: 1, retryDelay: finnhubRetryDelay);

        var yahooMarketDataTimeout = TimeSpan.FromSeconds(10);
        services.AddHttpClient(YahooMarketDataService.HttpClientName, client =>
        {
            client.BaseAddress = new Uri("https://query1.finance.yahoo.com");
            client.Timeout = yahooMarketDataTimeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (compatible; FinanceSentry/1.0; +https://finance-sentry.local)");
        })
            .AddProviderResilience(yahooMarketDataTimeout);

        var rssTimeout = TimeSpan.FromSeconds(20);
        services.AddHttpClient(RssMarketNewsService.HttpClientName, client =>
        {
            client.Timeout = rssTimeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (compatible; FinanceSentry/1.0; +https://finance-sentry.local)");
        })
            .AddProviderResilience(rssTimeout);

        // Yahoo's quoteSummary/calendarEvents endpoint requires a cookie + crumb pair. Share one
        // CookieContainer across handler rotations so the seeded consent cookies persist as long as
        // the crumb the service caches. A browser-like UA is required or Yahoo rejects the request.
        var yahooEarningsCookies = new System.Net.CookieContainer();
        var yahooEarningsTimeout = TimeSpan.FromSeconds(12);
        services.AddHttpClient(YahooEarningsCalendarService.HttpClientName, client =>
        {
            client.Timeout = yahooEarningsTimeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
        })
            .AddProviderResilience(yahooEarningsTimeout)
        .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            CookieContainer = yahooEarningsCookies,
            UseCookies = true,
            AutomaticDecompression = System.Net.DecompressionMethods.All,
        })
        .SetHandlerLifetime(TimeSpan.FromHours(2));

        // SEC EDGAR (filings + XBRL fundamentals). SEC policy REQUIRES a descriptive User-Agent
        // with contact info and permits gzip; a generic UA gets throttled/blocked.
        var secTimeout = TimeSpan.FromSeconds(15);
        // The SEC edge answers 403 to a User-Agent with no email contact (#1443): the guard handler (outermost,
        // so resilience never retries it) refuses to send without one, and the ticker map reports it unhealthy.
        services.AddOptions<SecEdgarOptions>().Bind(config.GetSection(SecEdgarOptions.SectionName));
        services.AddTransient<SecContactGuardHandler>();
        services.AddTransient<SecRequestPacingHandler>();
        services.AddKeyedSingleton(SecRequestPacingHandler.PacerKey, (sp, _) =>
            RequestPacer.PerSecond(sp.GetRequiredService<IOptions<SecEdgarOptions>>().Value.RequestsPerSecond, sp.GetRequiredService<TimeProvider>()));

        services.AddHttpClient(SecEdgarService.HttpClientName, (sp, client) =>
        {
            client.Timeout = secTimeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                SecEdgarOptions.UserAgentFor(sp.GetRequiredService<IOptions<SecEdgarOptions>>().Value.Contact));
            client.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip, deflate");
        })
            .AddHttpMessageHandler<SecContactGuardHandler>()
            .AddProviderResilience(secTimeout)
            .AddHttpMessageHandler<SecRequestPacingHandler>()
        .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.All,
        });

        // MarketBeat daily ratings page (analyst actions market-wide sweep). A browser-like UA is
        // required or the page returns a challenge instead of the table.
        var marketBeatTimeout = TimeSpan.FromSeconds(20);
        services.AddHttpClient(MarketBeatAnalystActionsSource.HttpClientName, client =>
        {
            client.Timeout = marketBeatTimeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
        })
            .AddProviderResilience(marketBeatTimeout)
        .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.All,
        });

        // Yahoo quoteSummary valuation modules (feature 030, US2) — same crumb + cookie dance with its
        // own isolated CookieContainer so its crumb/cookies don't collide with the analyst client.
        var yahooValuationCookies = new System.Net.CookieContainer();
        var yahooValuationTimeout = TimeSpan.FromSeconds(12);
        services.AddHttpClient(YahooValuationDataService.HttpClientName, client =>
        {
            client.Timeout = yahooValuationTimeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
        })
            .AddProviderResilience(yahooValuationTimeout)
        .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            CookieContainer = yahooValuationCookies,
            UseCookies = true,
            AutomaticDecompression = System.Net.DecompressionMethods.All,
        })
        .SetHandlerLifetime(TimeSpan.FromHours(2));

        services.AddScoped<IMarketDataService, YahooMarketDataService>();
        services.AddSingleton<IPriceHistoryService, YahooPriceHistoryService>();
        services.AddSingleton<IPriceBarService, YahooPriceBarService>();
        services.AddScoped<PositionReturnsReader>();
        services.AddScoped<DisposalTaxContextReader>();
        services.AddScoped<IMarketNewsService, RssMarketNewsService>();
        services.AddScoped<IMacroCalendarService, MacroCalendarService>();
        services.AddScoped<IThesisEventRecorder, ThesisEventRecorder>();
        services.AddScoped<IResearchWriteScope, ResearchWriteScope>();
        services.AddScoped<ThesisOriginReader>();

        // Scoped: its fundamentals/price reads are cached per request, so the save-time breach check (#1571)
        // asks each provider once however many triggers a save carries. The monitor run makes its own
        // per-run instance instead, so one long run's cache cannot outlive it.
        services.AddScoped<LiveThesisTriggerEvaluator>();
        services.AddScoped<IThesisPerformanceCalculator, ThesisPerformanceCalculator>();
        services.Configure<FrictionConfig>(config.GetSection(FrictionConfig.SectionName));
        services.Configure<RelativePerformanceConfig>(config.GetSection(RelativePerformanceConfig.SectionName));
        services.AddScoped<BenchmarkRelativeCalculator>();
        services.AddScoped<IBenchmarkTrackRecordMaterializer, BenchmarkTrackRecordMaterializer>();

        // Singleton: holds the cached Yahoo crumb + per-ticker event cache across requests.
        services.AddSingleton<IEarningsCalendarService, YahooEarningsCalendarService>();

        // Singleton: caches the ticker->CIK map + per-ticker EDGAR results across requests. The same
        // instance is also the source's health reader, so get_sync_health reports the map's state (#1375).
        services.AddSingleton<SecEdgarService>();
        services.AddSingleton<ISecEdgarService>(sp => sp.GetRequiredService<SecEdgarService>());
        services.AddSingleton<IDataSourceHealthReader>(sp => sp.GetRequiredService<SecEdgarService>());
        services.AddFundamentalsChain(config);

        // Analyst-actions sources. MarketBeat is the sole per-action source since the Yahoo
        // quoteSummary scraper was retired (feature 037, US2); the Enabled flag keeps its demotion a
        // config flip (FR-004). Registered under IAnalystActionsSource so the job resolves the set.
        if (analystSources.Marketbeat.Enabled)
        {
            services.AddSingleton<MarketBeatAnalystActionsSource>();
            services.AddSingleton<IAnalystActionsSource>(sp => sp.GetRequiredService<MarketBeatAnalystActionsSource>());
        }
        services.AddSingleton<IAnalystSourceHealth, AnalystSourceHealth>();

        // Structured monthly consensus (feature 037). Always registered — the service no-ops via
        // IsConfigured when no key is present, keeping the DI graph stable across environments.
        services.AddSingleton<IRecommendationTrendsService, FinnhubRecommendationTrendsService>();
        // Reference universe (stage A of the discovery funnel): lists as data, refreshed weekly. The S&P 500 port
        // reads the table and falls back to the embedded seed (Sp500ConstituentSource).
        services.Configure<ReferenceUniverseOptions>(config.GetSection(ReferenceUniverseOptions.SectionName));
        var referenceTimeout = TimeSpan.FromSeconds(
            config.GetSection(ReferenceUniverseOptions.SectionName).Get<ReferenceUniverseOptions>()?.RequestTimeoutSeconds
            ?? new ReferenceUniverseOptions().RequestTimeoutSeconds);
        services.AddHttpClient(ReferenceDatasetHttp.HttpClientName, client =>
        {
            client.Timeout = referenceTimeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("FinanceSentry/1.0");
        })
            .AddProviderResilience(referenceTimeout, maxRetries: 2)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AutomaticDecompression = System.Net.DecompressionMethods.All,
            });
        services.AddScoped<IReferenceListFeed, Sp500ConstituentsFeed>();
        services.AddScoped<IReferenceListFeed, Nasdaq100Feed>();
        services.AddScoped<IReferenceListFeed, FinanceDatabaseFeed>();
        services.AddScoped<IReferenceListFeed, ThemeListFeed>();
        services.AddScoped<IReferenceUniverseRepository, ReferenceUniverseRepository>();
        services.AddScoped<ReferenceUniverseRefresher>();
        services.AddScoped<ReferenceUniverseRefreshJob>();

        // Coverage universe ("our own index", stage 1 of the discovery funnel): capped list of companies with
        // deterministic add and remove rules, evaluated daily. The Core port feeds the construction screen.
        services.Configure<CoverageOptions>(config.GetSection(CoverageOptions.SectionName));
        services.AddScoped<ICoverageRepository, CoverageRepository>();
        services.AddScoped<ICoverageVerdictSource, ScorecardCoverageVerdictSource>();
        services.AddScoped<CoverageSnapshotReader>();
        services.AddScoped<CoverageEvaluator>();
        services.AddScoped<ICoverageEventReviewer, CoverageEventReviewer>();
        services.AddScoped<CoverageExplainer>();
        services.AddScoped<CoverageEvaluationJob>();
        services.AddScoped<ICoverageMemoRepository, CoverageMemoRepository>();
        services.AddScoped<CoverageMemoWriter>();
        services.AddScoped<CoverageMemoJob>();
        services.AddScoped<ICoverageUniverseReader, CoverageUniverseReader>();
        services.AddScoped<IReferenceUniverseReader, ReferenceUniverseReader>();

        // Screens (stage 5 of the discovery funnel): deterministic nominations into the candidate path, tagged with the
        // screen that fired. The earnings window rides the Finnhub client and key registered above.
        services.Configure<ScreenOptions>(config.GetSection(ScreenOptions.SectionName));
        services.AddSingleton<IEarningsWindowSource, FinnhubEarningsWindowSource>();
        services.AddScoped<ScreenUniverse>();
        services.AddScoped<IScreen, FundamentalsScreen>();
        services.AddScoped<IScreen, CatalystScreen>();
        services.AddScoped<IScreen, RelativeStrengthScreen>();
        services.AddScoped<ScreenNominator>();
        services.AddScoped<ScreenNominationJob>();
        services.AddSingleton<Core.Interfaces.IIndexConstituentSource, Sp500ConstituentSource>();

        // Catalyst detection (discovery funnel stage 7): the daily 8-K scan over the reference universe and the GDELT
        // attention measure per theme. Provider rates are enforced by one keyed pacer each: the SEC's fair-access ceiling is
        // 10 requests a second (this stays at Catalyst:SecRequestsPerSecond) and GDELT answers 429 to this host even at one request per 6 s (Catalyst:GdeltMinIntervalSeconds).
        services.Configure<CatalystOptions>(config.GetSection(CatalystOptions.SectionName));
        services.AddKeyedSingleton(CatalystPacers.Sec, (sp, _) =>
            RequestPacer.PerSecond(sp.GetRequiredService<IOptions<CatalystOptions>>().Value.SecRequestsPerSecond, sp.GetRequiredService<TimeProvider>()));
        services.AddKeyedSingleton(CatalystPacers.Gdelt, (sp, _) =>
            new RequestPacer(
                TimeSpan.FromSeconds(Math.Max(1, sp.GetRequiredService<IOptions<CatalystOptions>>().Value.GdeltMinIntervalSeconds)),
                sp.GetRequiredService<TimeProvider>()));
        var gdeltTimeout = TimeSpan.FromSeconds(30);
        services.AddHttpClient(GdeltTimelineClient.HttpClientName, client =>
        {
            client.Timeout = gdeltTimeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("FinanceSentry/1.0");
        })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AutomaticDecompression = System.Net.DecompressionMethods.All,
            });
        services.AddScoped<IEdgarFullTextSearch, EdgarFullTextSearch>();
        services.AddScoped<IGdeltTimelineClient, GdeltTimelineClient>();
        services.AddScoped<ICatalystRepository, CatalystRepository>();
        services.AddScoped<IThemeAttentionRepository, ThemeAttentionRepository>();
        services.AddScoped<CatalystFilingScanner>();
        services.AddScoped<CatalystDetector>();
        services.AddScoped<ThemeAttentionRefresher>();
        services.AddScoped<IThemeAttentionReader, ThemeAttentionReader>();
        services.AddScoped<CatalystDetectionJob>();
        services.AddScoped<ThemeAttentionRefreshJob>();

        services.AddScoped<IAnalystUniverseService, AnalystUniverseService>();

        // Stage 1 of the #558 scan funnel. Scoped like its collaborators (quote reads and the analyst
        // action repository are scoped), and read by Radar's universe sync through the Core port.
        services.AddScoped<Core.Interfaces.IScanShortlistSource, ScanShortlistService>();
        services.AddScoped<Core.Interfaces.IAnalystActionFeedReader, Infrastructure.Persistence.AnalystActionFeedReader>();

        // Valuation snapshot services (feature 030, US2). Both scoped: the valuation service depends on
        // the scoped IMarketDataService for price/staleness, and its crumb still caches within each
        // request/job scope (where the ticker and all its peers are resolved on one instance).
        services.AddScoped<IValuationDataService, YahooValuationDataService>();
        services.AddScoped<IValuationHistoryService, ValuationHistoryService>();

        // TrendForce press-center page source (feature 030, US3). A browser-like UA is required or the
        // page returns a challenge instead of the article list. Registered under INewsPageSource so the
        // news job resolves page sources as an IEnumerable.
        var trendForceTimeout = TimeSpan.FromSeconds(20);
        services.AddHttpClient(TrendForcePageSource.HttpClientName, client =>
        {
            client.Timeout = trendForceTimeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
        })
            .AddProviderResilience(trendForceTimeout)
        .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.All,
        });

        services.AddScoped<INewsPageSource, TrendForcePageSource>();

        // Research retrieval (feature 036). Embeddings go through a configurable OpenAI-compatible
        // endpoint; when disabled (default), indexing still stores chunks for lexical-only search.
        var retrievalOptions = config.GetSection(ResearchRetrievalOptions.SectionName)
            .Get<ResearchRetrievalOptions>() ?? new ResearchRetrievalOptions();
        var embeddingTimeout = TimeSpan.FromSeconds(Math.Max(1, retrievalOptions.Embedding.TimeoutSeconds));
        services.AddHttpClient(ConfiguredEmbeddingService.HttpClientName, client =>
        {
            client.Timeout = embeddingTimeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (compatible; FinanceSentry/1.0; +https://finance-sentry.local)");
        })
            .AddProviderResilience(embeddingTimeout, maxRetries: 0);
        services.AddSingleton<IEmbeddingService, ConfiguredEmbeddingService>();
        services.AddSingleton<IResearchChunker, ResearchChunker>();
        services.AddScoped<IResearchCorpusSourceReader, ResearchCorpusSourceReader>();
        services.AddScoped<IResearchIndexer, ResearchIndexer>();
        services.AddScoped<IResearchRetriever, ResearchRetriever>();

        services.AddScoped<NewsSourceFetcher>();
        services.AddScoped<NewsIngestionJob>();
        services.AddScoped<NewsSourceRecoveryJob>();
        services.AddScoped<NewsSourceSeedJob>();
        services.AddScoped<AnalystActionsIngestionJob>();
        services.AddScoped<MacroCalendarSeedJob>();
        services.AddScoped<MacroEventAlertJob>();
        services.AddScoped<ThesisMonitorJob>();
        services.AddScoped<ThesisTrackRecordSnapshotJob>();
        services.AddScoped<CandidateExpiryJob>();
        services.AddScoped<RecommendationTriggerJob>();
        services.AddScoped<RecommendationExpiryJob>();
        services.AddScoped<ThesisRevisionExpiryJob>();
        services.AddScoped<RecommendationOutcomeJob>();
        services.AddScoped<OpportunityScanJob>();
        services.AddScoped<ResearchIndexingJob>();
        services.AddScoped<ActionTicketsGeneratorJob>();
        services.AddScoped<PolicyReviewJob>();
        services.AddScoped<LookaheadUniverse>();
        services.AddSingleton<IRecurringJobAgeReader, HangfireRecurringJobAgeReader>();
        services.AddScoped<EarningsAheadJob>();
        services.AddScoped<ReviewDueRaiser>();
        services.AddScoped<EarningsPassedJob>();
        services.AddScoped<CatalystPassedJob>();
        services.AddScoped<FilingWatchJob>();
        services.AddScoped<AnalystRatingChangeAlertJob>();
        services.AddScoped<LookaheadSilenceMonitorJob>();
        services.AddScoped<NewsMaterialityJob>();
        services.AddScoped<GeopoliticsSourceSeedJob>();
        services.AddScoped<ThesisSourceRetirementJob>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IntradayMoveSentinelJob>();

        services.AddSingleton<IJobRegistrar, JobRegistrar>();

        return services;
    }
}
