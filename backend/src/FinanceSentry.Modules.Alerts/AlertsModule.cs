namespace FinanceSentry.Modules.Alerts;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Alerts.Application.DataSourceFailures;
using FinanceSentry.Modules.Alerts.Application.Services;
using FinanceSentry.Modules.Alerts.Domain.Ports;
using FinanceSentry.Modules.Alerts.Domain.Repositories;
using FinanceSentry.Modules.Alerts.Infrastructure.Jobs;
using FinanceSentry.Modules.Alerts.Infrastructure.Persistence;
using FinanceSentry.Modules.Alerts.Infrastructure.Persistence.Repositories;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using FinanceSentry.Infrastructure.Persistence;

public static class AlertsModule
{
    // The table the app has always recorded these migrations in, shared with other modules. The design-time factory
    // reads it too; a new name would make the app apply every migration again on a database that has them.
    public const string MigrationsHistoryTable = "__EFMigrationsHistory";

    internal sealed class ModuleRegistrar : IModuleRegistrar
    {
        public void Register(IServiceCollection services, IConfiguration config)
            => services.AddAlertsModule(config);
    }

    private sealed class JobRegistrar : IJobRegistrar
    {
        public void RegisterJobs(IServiceProvider sp)
        {
            sp.GetRequiredService<IRecurringJobManager>()
                .AddOrUpdate<AlertPurgeJob>("alert-purge", job => job.ExecuteAsync(CancellationToken.None), Cron.Monthly());
            sp.GetRequiredService<IRecurringJobManager>()
                .AddOrUpdate<AlertExpiryJob>("alert-expiry", job => job.ExecuteAsync(CancellationToken.None), Cron.Daily());
            // Folded in from the retired Liquidity module (#1531); the job id is unchanged so the
            // existing recurring-job row is updated in place rather than duplicated.
            sp.GetRequiredService<IRecurringJobManager>()
                .AddOrUpdate<LiquiditySentinelJob>("liquidity-sentinel", job => job.ExecuteAsync(CancellationToken.None), Cron.Daily());
            sp.GetRequiredService<IRecurringJobManager>()
                .AddOrUpdate<DataSourceIssueJob>(DataSourceIssueJob.Id, job => job.ExecuteAsync(CancellationToken.None), DataSourceIssueJob.Schedule);
        }
    }

    public static IServiceCollection AddAlertsModule(
        this IServiceCollection services, IConfiguration config)
    {
        services.AddUpdatedAtStamping();
        services.AddDbContext<AlertsDbContext>(
            (sp, o) => o.UseNpgsql(config.GetConnectionString("Default")!, b => b.MigrationsHistoryTable(MigrationsHistoryTable, "public")).UseUpdatedAtStamping(sp));
        services.AddOwnedRowEraser<AlertsDbContext>("Alerts");
        services.AddOwnedRowExporter<AlertsDbContext>("Alerts");

        services.AddScoped<IAlertRepository, AlertRepository>();
        services.AddScoped<IAlertGeneratorService, AlertGeneratorService>();
        services.AddScoped<IMaterialAlertReader, Infrastructure.Persistence.MaterialAlertReader>();
        services.AddScoped<IAlertFireHistoryReader, AlertFireHistoryReader>();
        // #673: published read port - the Integration adapter reaches Alerts only through it.
        services.AddScoped<IAlertsByTypeReader, AlertsByTypeReader>();
        services.AddSingleton<FinanceSentry.Core.Connections.ISyncDayRecorder, SyncDayRecorder>();
        services.AddScoped<FinanceSentry.Core.Connections.ISyncStreakReader, SyncStreakReader>();
        services.AddScoped<SyncStreakService>();
        services.AddSyncFailureIssues(config);
        services.AddScoped<AlertPurgeJob>();
        services.AddScoped<AlertExpiryJob>();
        services.AddScoped<LiquiditySentinelJob>();
        services.TryAddSingleton(TimeProvider.System);

        services.AddSingleton<IJobRegistrar, JobRegistrar>();

        return services;
    }

    /// <summary>
    /// Scans the data sources held in this process every 15 minutes and files them as <paramref name="processName"/>, for a
    /// host that holds data sources of its own and runs no Hangfire server, such as the MCP host.
    /// </summary>
    public static IServiceCollection AddDataSourceIssueScanner(this IServiceCollection services, string processName)
    {
        services.Replace(ServiceDescriptor.Singleton(new DataSourceIssueProcess(processName)));
        services.AddHostedService<DataSourceIssueScanner>();
        return services;
    }
}
