namespace FinanceSentry.Modules.BankSync;

using FinanceSentry.Core.Connections;
using FinanceSentry.Infrastructure.Connections;
using FinanceSentry.Infrastructure.Logging;
using FinanceSentry.Modules.BankSync.Application.Connections;
using FinanceSentry.Modules.BankSync.Application.Services;
using FinanceSentry.Modules.BankSync.Application.Services.CategoryMapping;
using FinanceSentry.Modules.BankSync.Application.Services.DetectionPhrases;
using FinanceSentry.Modules.BankSync.Domain.Interfaces;
using FinanceSentry.Modules.BankSync.Domain.Repositories;
using FinanceSentry.Modules.BankSync.Infrastructure.Categorization;
using FinanceSentry.Modules.BankSync.Infrastructure.FeatureFlags;
using FinanceSentry.Modules.BankSync.Infrastructure.Jobs;
using FinanceSentry.Modules.BankSync.Infrastructure.Maintenance;
using FinanceSentry.Modules.BankSync.Infrastructure.Monobank;
using FinanceSentry.Modules.BankSync.Infrastructure.Performance;
using FinanceSentry.Modules.BankSync.Infrastructure.Persistence;
using FinanceSentry.Modules.BankSync.Infrastructure.Persistence.Repositories;
using FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;
using FinanceSentry.Modules.BankSync.Infrastructure.TrueLayer;
using FinanceSentry.Modules.BankSync.Infrastructure.Services;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Infrastructure.Encryption;
using FinanceSentry.Infrastructure.Http;
using FinanceSentry.Infrastructure.Links;
using FinanceSentry.Modules.BankSync.Infrastructure.Encryption;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using FinanceSentry.Infrastructure.Persistence;

public static class BankSyncModule
{
    // The table the app has always recorded these migrations in, shared with other modules. The design-time factory
    // reads it too; a new name would make the app apply every migration again on a database that has them.
    public const string MigrationsHistoryTable = "__EFMigrationsHistory";

    internal sealed class ModuleRegistrar : IModuleRegistrar
    {
        public void Register(IServiceCollection services, IConfiguration config)
            => services.AddBankSyncModule(config);
    }

    /// <summary>
    /// Worker role only (issue #613): the key, its startup validation, and startup rotation of this
    /// module's credential stores. Loaded by the API host; never by the MCP host, which crash-looped
    /// for three days after #609 because it inherited the key validation without holding the key.
    /// </summary>
    private sealed class WorkerRegistrar : IWorkerRegistrar
    {
        public void Register(IServiceCollection services, IConfiguration config)
        {
            services.AddCredentialEncryption(config);
            services.AddScoped<ICredentialRotationTarget, MonobankCredentialRotationTarget>();
            services.AddScoped<ICredentialRotationTarget, TrueLayerConnectionRotationTarget>();
            services.AddScoped<ICredentialRotationTarget, EnableBankingConnectionRotationTarget>();
        }
    }

    private sealed class JobRegistrar : IJobRegistrar
    {
        public void RegisterJobs(IServiceProvider sp)
        {
            var mgr = sp.GetRequiredService<IRecurringJobManager>();

            mgr.AddOrUpdate<SyncScheduler>(
                "bank-account-sync-scheduler",
                s => s.ScheduleAllActiveAccounts(CancellationToken.None),
                "*/10 * * * *");

            mgr.AddOrUpdate<DataRetentionJob>(
                "data-retention",
                job => job.RunAsync(false, CancellationToken.None),
                Cron.Monthly());

            mgr.AddOrUpdate<CredentialBackupJob>(
                "credential-backup",
                job => job.RunAsync(CancellationToken.None),
                Cron.Weekly());

            // Retired by 044: CategorySpikeDetectionJob supersedes it. Hangfire keeps recurring
            // definitions in storage, so an already-deployed schedule has to be withdrawn by name.
            mgr.RemoveIfExists("unusual-spend-detection");

            mgr.AddOrUpdate<SubscriptionDetectionJob>(
                "subscription-detection",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily());

            // Retired by 1217: a price change is alerted where detection observes it (SubscriptionDetectionResultService),
            // not by a daily comparison against a baseline. The stored schedule has to be withdrawn by name.
            mgr.RemoveIfExists("price-hike-detection");

            mgr.AddOrUpdate<DuplicateChargeDetectionJob>(
                "duplicate-charge-detection",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily());
            mgr.AddOrUpdate<CategorySpikeDetectionJob>(
                "category-spike-detection",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily());
            mgr.AddOrUpdate<CoverageSentinelJob>(
                "coverage-sentinel",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily());
            mgr.AddOrUpdate<FxSpreadDetectionJob>(
                "fx-spread-detection",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily());

            // Retired by the atomic sync claim (#931): the reaper is crash recovery only, run by the startup
            // sweep. Hangfire keeps recurring definitions in storage, so withdraw the old schedule by name.
            mgr.RemoveIfExists("stale-sync-reaper");

            mgr.AddOrUpdate<ConsentExpiryReminderJob>(
                "consent-expiry-reminder",
                job => job.ExecuteAsync(CancellationToken.None),
                Cron.Daily());

            // First of the month, after the FX refresh and daily sentinels have run, so the
            // statement's USD totals use that day's rates (#434 S5).
            mgr.AddOrUpdate<FamilyClearingStatementJob>(
                "family-clearing-statement",
                job => job.ExecuteAsync(CancellationToken.None),
                "0 9 1 * *");
        }
    }

    /// <summary>
    /// Startup sweep: a job still "running"/account still "syncing" from before this process started was
    /// orphaned mid-sync and would otherwise stay claimed forever — reap those first, then (re)schedule
    /// the active accounts. A sync begun since the process started is not touched.
    /// </summary>
    private sealed class StartupSweep : IStartupSweep
    {
        public void Enqueue(IServiceProvider sp)
        {
            var jobs = sp.GetRequiredService<IBackgroundJobClient>();

            jobs.Enqueue<StaleSyncReaperJob>(
                job => job.ExecuteAsync(DateTime.UtcNow, CancellationToken.None));

            jobs.Enqueue<SyncScheduler>(
                s => s.ScheduleAllActiveAccounts(CancellationToken.None));
        }
    }


    public static IServiceCollection AddBankSyncModule(
        this IServiceCollection services, IConfiguration config)
    {
        services.AddConnectionHealthShadow(config);
        var connectionString = config.GetConnectionString("Default")!;

        services.AddUpdatedAtStamping();
        services.AddDbContext<BankSyncDbContext>((sp, o) => o.UseNpgsql(connectionString, b => b.MigrationsHistoryTable(MigrationsHistoryTable, "public")).UseUpdatedAtStamping(sp));
        services.AddScoped<IUserDataEraser, BankSyncUserDataEraser>();
        services.AddOwnedRowExporter<BankSyncDbContext>("BankSync");
        services.AddScoped<IUserCredentialRevoker, BankSyncCredentialRevoker>();

        services.Configure<HygieneSentinelsOptions>(config.GetSection(HygieneSentinelsOptions.SectionName));

        // Credential encryption and key rotation are NOT registered here: they belong to the worker
        // role (WorkerRegistrar below). Every handler that injects ICredentialEncryptionService is a
        // connect/sync path the API alone dispatches; the MCP host serves this module's queries over
        // the same rows without ever decrypting a credential (issue #613).

        services.AddScoped<IBankAccountRepository, BankAccountRepository>();
        services.AddScoped<ITransactionRepository, TransactionRepository>();
        services.AddScoped<ISyncJobRepository, SyncJobRepository>();
        services.AddScoped<IMonobankCredentialRepository, MonobankCredentialRepository>();
        services.AddScoped<ITrueLayerConnectionRepository, TrueLayerConnectionRepository>();
        services.AddScoped<IEnableBankingConnectionRepository, EnableBankingConnectionRepository>();

        // Required: existing transaction hashes are only comparable under the same key, so a host without it must not start.
        services.AddOptions<DeduplicationOptions>()
            .BindConfiguration(DeduplicationOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<ITransactionDeduplicationService>(
            sp => new TransactionDeduplicationService(sp.GetRequiredService<IOptions<DeduplicationOptions>>().Value.MasterKeyBase64));

        services.AddSingleton<ICategoryResolver, CategoryResolver>();
        services.AddSingleton<IDetectionPhraseProvider, DetectionPhraseProvider>();
        // Stateless over the singleton resolver — the per-user installment plans are a call
        // argument, never cached here.
        services.AddSingleton<ITransactionCategorizer, TransactionCategorizer>();
        services.AddScoped<ICategoryReadService, CategoryReadService>();

        services.AddOptions<MonobankOptions>()
            .BindConfiguration(MonobankOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddHttpClient<MonobankHttpClient>((sp, client) =>
                client.BaseAddress = new Uri(sp.GetRequiredService<IOptions<MonobankOptions>>().Value.BaseUrl))
            .AddMonobankResilience();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<MonobankBalanceCache>();
        services.AddScoped<IMonobankAdapter, MonobankAdapter>();
        services.AddScoped<MonobankAdapter>();
        services.AddScoped<IBankProvider>(sp => sp.GetRequiredService<MonobankAdapter>());

        // Optional integration: validation only constrains what is set, so a host without TrueLayer keys
        // still starts. PublicApiBaseUrl is a root key shared with the redirect-URI builders.
        services.AddOptions<TrueLayerOptions>()
            .BindConfiguration(TrueLayerOptions.SectionName)
            .Configure<IConfiguration>((o, root) =>
            {
                if (!string.IsNullOrEmpty(root["PublicApiBaseUrl"]))
                    o.PublicApiBaseUrl = root["PublicApiBaseUrl"]!;
            })
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<TrueLayerOptions>, TrueLayerOptionsValidator>();
        services.AddHttpClient(TrueLayerHttpClient.AuthClientName, (sp, c) =>
                c.BaseAddress = new Uri(sp.GetRequiredService<IOptions<TrueLayerOptions>>().Value.AuthBaseUrl))
            .AddProviderResilience(ProviderHttpResilience.DefaultTimeout);
        services.AddHttpClient(TrueLayerHttpClient.ApiClientName, (sp, c) =>
                c.BaseAddress = new Uri(sp.GetRequiredService<IOptions<TrueLayerOptions>>().Value.ApiBaseUrl))
            .AddProviderResilience(ProviderHttpResilience.DefaultTimeout);
        services.AddSingleton<ITrueLayerClient, TrueLayerHttpClient>();
        services.AddSingleton<TrueLayerCategoryMapper>();
        services.AddScoped<TrueLayerAdapter>();
        services.AddScoped<IBankProvider>(sp => sp.GetRequiredService<TrueLayerAdapter>());

        // Optional like TrueLayer: a host without the application id and key still starts.
        services.AddOptions<EnableBankingOptions>()
            .BindConfiguration(EnableBankingOptions.SectionName)
            .Configure<IConfiguration>((o, root) =>
            {
                if (!string.IsNullOrEmpty(root["PublicApiBaseUrl"]))
                    o.PublicApiBaseUrl = root["PublicApiBaseUrl"]!;
            })
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<EnableBankingOptions>, EnableBankingOptionsValidator>();
        services.AddHttpClient(EnableBankingHttpClient.ClientName, (sp, c) =>
                c.BaseAddress = new Uri(sp.GetRequiredService<IOptions<EnableBankingOptions>>().Value.ApiBaseUrl))
            .AddProviderResilience(ProviderHttpResilience.DefaultTimeout);
        services.AddSingleton<IEnableBankingClient, EnableBankingHttpClient>();
        services.AddScoped<EnableBankingAdapter>();
        services.AddScoped<IBankProvider>(sp => sp.GetRequiredService<EnableBankingAdapter>());

        services.AddScoped<IBankProviderFactory, BankProviderFactory>();

        services.AddScoped<IBankSyncLogger, BankSyncLogger>();
        services.AddSingleton<MonobankFailureClassifier>();
        services.AddSingleton<TrueLayerFailureClassifier>();
        services.AddSingleton<EnableBankingFailureClassifier>();
        services.AddScoped<IBankConnectionHealth, BankConnectionHealth>();
        services.AddScoped<IScheduledSyncService, ScheduledSyncService>();
        services.AddScoped<IProviderHistoryFetcher, ProviderHistoryFetcher>();
        services.AddScoped<IRetiredPendingRepairService, RetiredPendingRepairService>();
        services.AddScoped<ITransactionSyncCoordinator, TransactionSyncCoordinator>();
        services.AddScoped<ITrueLayerTokenRefreshService, TrueLayerTokenRefreshService>();
        services.AddScoped<IAccountLifecycle, AccountLifecycle>();
        services.AddScoped<IAccountDiscoveryService, AccountDiscoveryService>();
        services.AddConnectionHealthProbe<BankConnectionHealthProbe>();
        services.AddScoped<IConnectionHealthReader, BankConnectionHealthReader>();

        services.AddScoped<IAggregationService, AggregationService>();
        services.AddScoped<ICommittedOutflowPolicy, CommittedOutflowPolicy>();
        services.AddScoped<IMoneyFlowStatisticsService, MoneyFlowStatisticsService>();
        services.AddScoped<IDashboardQueryService, DashboardQueryService>();
        services.AddScoped<IFlowBreakdownService, FlowBreakdownService>();
        services.AddScoped<ITransferDetectionService, TransferDetectionService>();

        services.AddScoped<ICounterpartyRepository, CounterpartyRepository>();
        services.AddScoped<ICounterpartyClassificationService, CounterpartyClassificationService>();
        services.AddScoped<ICommittedMerchantPinRepository, CommittedMerchantPinRepository>();

        services.AddScoped<IPaydayTransferSettingsRepository, PaydayTransferSettingsRepository>();
        // The public currency endpoint needs no token and gets no retry pipeline: Monobank's 429 backoff (up to minutes)
        // would hang a page load; the source caches and serves the last rate instead.
        services.AddHttpClient(MonobankEurRateSource.HttpClientName, (sp, client) =>
        {
            client.BaseAddress = new Uri(sp.GetRequiredService<IOptions<MonobankOptions>>().Value.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(10);
        });
        services.AddSingleton<IEurUahRateSource, MonobankEurRateSource>();

        services.AddScoped<IBankingAccountsReader, BankingAccountsReader>();
        services.AddScoped<IAccountScopeChangeReader, BankAccountScopeChangeReader>();
        services.AddScoped<IBankingTransactionReader, BankingTransactionReader>();
        services.AddScoped<ICommitmentTransactionReader, CommitmentTransactionReader>();
        services.AddScoped<IBankingTotalsReader, BankingTotalsReader>();
        services.AddScoped<IMonthlyCategorySpendReader, MonthlyCategorySpendReader>();
        services.AddScoped<IHonestMonthlyFlowReader, HonestMonthlyFlowReader>();

        services.AddScoped<ScheduledSyncJob>();
        services.AddScoped<SyncScheduler>();
        services.AddScoped<DataRetentionJob>();
        services.AddScoped<CredentialBackupJob>();
        services.AddScoped<SubscriptionDetectionJob>();
        services.AddScoped<StaleSyncReaperJob>();
        services.AddScoped<ConsentExpiryReminderJob>();
        services.AddScoped<DuplicateChargeDetectionJob>();
        services.AddScoped<CategorySpikeDetectionJob>();
        services.AddScoped<CoverageSentinelJob>();
        services.AddScoped<CoverageHoleStartRepairService>();
        services.AddScoped<ICoverageHoleReader, CoverageHoleReader>();
        services.AddScoped<FxSpreadDetectionJob>();
        services.AddCompanionLinks();
        services.AddScoped<FamilyClearingStatementJob>();

        services.AddOptions<FeatureFlagOptions>().BindConfiguration(FeatureFlagOptions.SectionName);
        services.AddSingleton<IFeatureFlagService, FeatureFlagService>();
        services.AddScoped<EFQueryLoggerInterceptor>();

        services.AddSingleton<IJobRegistrar, JobRegistrar>();
        services.AddSingleton<IStartupSweep, StartupSweep>();

        return services;
    }
}
