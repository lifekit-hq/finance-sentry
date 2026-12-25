namespace FinanceSentry.Modules.CryptoSync;

using FinanceSentry.Core.Connections;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Infrastructure.Connections;
using FinanceSentry.Infrastructure.Http;
using FinanceSentry.Infrastructure.Encryption;
using FinanceSentry.Infrastructure.Observability.Hangfire;
using FinanceSentry.Modules.CryptoSync.Application.Services;
using FinanceSentry.Modules.CryptoSync.Domain.Interfaces;
using FinanceSentry.Modules.CryptoSync.Domain.Repositories;
using FinanceSentry.Modules.CryptoSync.Infrastructure.Binance;
using FinanceSentry.Modules.CryptoSync.Infrastructure.Connections;
using FinanceSentry.Modules.CryptoSync.Infrastructure.Encryption;
using FinanceSentry.Modules.CryptoSync.Infrastructure.Jobs;
using FinanceSentry.Modules.CryptoSync.Infrastructure.Persistence;
using FinanceSentry.Modules.CryptoSync.Infrastructure.Persistence.Repositories;
using FinanceSentry.Modules.CryptoSync.Infrastructure.RevolutX;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using FinanceSentry.Infrastructure.Persistence;

public static class CryptoSyncModule
{
    // The table the app has always recorded these migrations in, shared with other modules. The design-time factory
    // reads it too; a new name would make the app apply every migration again on a database that has them.
    public const string MigrationsHistoryTable = "__EFMigrationsHistory";

    internal sealed class ModuleRegistrar : IModuleRegistrar
    {
        public void Register(IServiceCollection services, IConfiguration config)
            => services.AddCryptoSyncModule(config);
    }

    private sealed class JobRegistrar : IJobRegistrar
    {
        public void RegisterJobs(IServiceProvider sp)
        {
            var jobs = sp.GetRequiredService<IRecurringJobManager>();
            jobs.AddOrUpdate<BinanceSyncJob>("binance-sync", job => job.ExecuteAsync(), "*/15 * * * *");
            jobs.AddOrUpdate<RevolutXSyncJob>("revolut-x-sync", job => job.ExecuteAsync(), "*/15 * * * *");
        }
    }

    public static IServiceCollection AddCryptoSyncModule(
        this IServiceCollection services, IConfiguration config)
    {
        services.AddConnectionHealthShadow(config);
        services.AddUpdatedAtStamping();
        services.AddDbContext<CryptoSyncDbContext>(
            (sp, o) => o.UseNpgsql(config.GetConnectionString("Default")!, b => b.MigrationsHistoryTable(MigrationsHistoryTable, "public")).UseUpdatedAtStamping(sp));
        services.AddOwnedRowEraser<CryptoSyncDbContext>("CryptoSync");
        services.AddOwnedRowExporter<CryptoSyncDbContext>("CryptoSync");
        services.AddScoped<IUserCredentialRevoker, CryptoSyncCredentialRevoker>();

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IJobFailureStreakStore, HangfireJobFailureStreakStore>();

        services.AddOptions<BinanceOptions>()
            .BindConfiguration(BinanceOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<RevolutXOptions>()
            .BindConfiguration(RevolutXOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddHttpClient<BinanceHttpClient>()
            .AddProviderResilience(ProviderHttpResilience.DefaultTimeout, maxRetries: 0);
        services.AddSingleton<BinanceHoldingsAggregator>();
        services.AddScoped<ICryptoExchangeAdapter, BinanceAdapter>();

        services.AddHttpClient<RevolutXHttpClient>()
            .AddProviderResilience(ProviderHttpResilience.DefaultTimeout, maxRetries: 0);
        services.AddSingleton<RevolutXHoldingsAggregator>();
        services.AddScoped<ICryptoExchangeAdapter, RevolutXAdapter>();

        services.AddScoped<CryptoExchangeAdapterRegistry>();
        services.AddSingleton<CostBasisCalculator>();
        services.AddSingleton<ForwardCostBasisLedger>();
        services.AddScoped<IExchangeCredentialRepository, ExchangeCredentialRepository>();
        // #493: this module's credential store joins key rotation.
        services.AddScoped<ICredentialRotationTarget, ExchangeCredentialRotationTarget>();
        services.AddScoped<ICryptoHoldingRepository, CryptoHoldingRepository>();
        services.AddScoped<ICryptoTradeRepository, CryptoTradeRepository>();
        services.AddScoped<ICryptoFlowEventRepository, CryptoFlowEventRepository>();
        services.AddScoped<ICryptoHoldingsReader, CryptoHoldingsReader>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICoinSymbolSource, VenueCoinSymbolSource>());
        services.AddScoped<IAccountScopeChangeReader, ExchangeScopeChangeReader>();
        services.AddScoped<ICryptoFlowReader, CryptoFlowReader>();
        services.AddScoped<ICryptoIncomeReader, CryptoIncomeReader>();
        services.AddScoped<ICryptoCostReader, CryptoCostReader>();
        services.AddSingleton<BinanceFailureClassifier>();
        services.AddSingleton<RevolutXFailureClassifier>();
        services.AddScoped<BinanceSyncJob>();
        services.AddScoped<RevolutXSyncJob>();
        services.AddConnectionHealthProbe<CryptoConnectionHealthProbe>();
        services.AddScoped<IConnectionHealthReader, CryptoConnectionHealthReader>();

        services.AddSingleton<IJobRegistrar, JobRegistrar>();

        return services;
    }
}
