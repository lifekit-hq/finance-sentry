namespace FinanceSentry.Modules.Alerts;

using FinanceSentry.Core.Connections;
using FinanceSentry.Modules.Alerts.Application.DataSourceFailures;
using FinanceSentry.Modules.Alerts.Application.SyncFailures;
using FinanceSentry.Modules.Alerts.Domain.Ports;
using FinanceSentry.Modules.Alerts.Infrastructure;
using FinanceSentry.Modules.Alerts.Infrastructure.ErrorTracker;
using FinanceSentry.Modules.Alerts.Infrastructure.Jobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sentry;
using Sentry.Extensibility;

internal static class SyncFailureIssuesRegistration
{
    public static IServiceCollection AddSyncFailureIssues(this IServiceCollection services, IConfiguration config)
    {
        services.AddSingleton<ISyncFailureReporter, SyncFailureReporter>();
        services.AddScoped<SyncFailureIssueService>();
        services.AddScoped<SyncFailureIssueJob>();
        services.AddSingleton<DataSourceIssueService>();
        services.AddScoped<DataSourceIssueJob>();
        services.TryAddSingleton(DataSourceIssueProcess.Api);
        // A host that started the SDK registers its own hub; any other gets the static one, which is disabled until started.
        services.TryAddSingleton<IHub>(HubAdapter.Instance);
        services.AddSingleton<ISyncFailureIssueTracker, SentrySyncFailureIssueTracker>();
        return services;
    }
}
