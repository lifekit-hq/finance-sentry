namespace FinanceSentry.Modules.Alerts.Infrastructure;

using FinanceSentry.Core.Connections;
using FinanceSentry.Modules.Alerts.Application.SyncFailures;
using FinanceSentry.Modules.Alerts.Infrastructure.Jobs;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

/// <summary>
/// Queues an issue when the connection-health policy first judges a sync past retrying: Failing, ActionRequired, or
/// Dormant after a week. One failed request never gets there, a refused credential included: the policy confirms a
/// credential loss only when a later attempt is refused too. The job client is resolved only when there is something to
/// queue, so a process without Hangfire can still record health.
/// </summary>
public sealed class SyncFailureReporter(IOptionsMonitor<SyncFailureIssueOptions> options, IServiceScopeFactory scopes)
    : ISyncFailureReporter
{
    public Task ReportAsync(ConnectionHealthSubject subject, ConnectionHealthEvaluation evaluation, CancellationToken ct = default)
    {
        var health = evaluation.Health;
        var pastRetries = evaluation.Outcome is ConnectionHealthOutcome.NotifyFailing
            or ConnectionHealthOutcome.NotifyActionRequired
            or ConnectionHealthOutcome.GoDormant;
        if (!pastRetries || subject.MirrorsConnection || !options.CurrentValue.Enabled
            || health is not { LastFailureClass: { } failureClass, FirstFailureAt: { } failingSince })
        {
            return Task.CompletedTask;
        }

        var report = new SyncFailureReport(
            subject.Provider, subject.Kind, subject.Id, subject.UserId, failureClass, SyncFailureIssueText.SafeCode(health.LastFailureCode),
            health.State, health.ConsecutiveFailures, failingSince);

        using var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<IBackgroundJobClient>()
            .Enqueue<SyncFailureIssueJob>(job => job.ExecuteAsync(report, CancellationToken.None));
        return Task.CompletedTask;
    }
}
