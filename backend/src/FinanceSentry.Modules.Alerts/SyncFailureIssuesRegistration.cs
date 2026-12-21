namespace FinanceSentry.Modules.Alerts;

using System.Net.Http.Headers;
using FinanceSentry.Core.Connections;
using FinanceSentry.Modules.Alerts.Application.SyncFailures;
using FinanceSentry.Modules.Alerts.Domain.Ports;
using FinanceSentry.Modules.Alerts.Infrastructure;
using FinanceSentry.Modules.Alerts.Infrastructure.GitHub;
using FinanceSentry.Modules.Alerts.Infrastructure.Jobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

internal static class SyncFailureIssuesRegistration
{
    public static IServiceCollection AddSyncFailureIssues(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<SyncFailureIssueOptions>(config.GetSection(SyncFailureIssueOptions.SectionName));
        services.AddSingleton<ISyncFailureReporter, SyncFailureReporter>();
        services.AddScoped<SyncFailureIssueService>();
        services.AddScoped<SyncFailureIssueJob>();
        services.AddHttpClient<ISyncFailureIssueTracker, GitHubSyncFailureIssueTracker>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptionsMonitor<SyncFailureIssueOptions>>().CurrentValue;
            client.BaseAddress = new Uri(options.ApiBaseUrl.TrimEnd('/') + "/");
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.Token);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("finance-sentry");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        });
        return services;
    }
}
