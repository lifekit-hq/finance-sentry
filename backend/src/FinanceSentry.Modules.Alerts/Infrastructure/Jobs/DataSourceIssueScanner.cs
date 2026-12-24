namespace FinanceSentry.Modules.Alerts.Infrastructure.Jobs;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

/// <summary>
/// Runs <see cref="DataSourceIssueJob"/> every <see cref="Period"/> in a process without Hangfire whose data sources only it
/// can read, such as the MCP host. One loop, so two scans never run at once. A failed scan is logged and the next one is its
/// retry, as with the API's recurring job; it never ends the loop, which would end every later scan.
/// </summary>
public sealed class DataSourceIssueScanner(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<DataSourceIssueScanner> logger) : BackgroundService
{
    /// <summary>The period of the API's <see cref="DataSourceIssueJob.Schedule"/>.</summary>
    public static readonly TimeSpan Period = TimeSpan.FromMinutes(15);

    // Made with the scanner, so the first scan is one Period after the host starts: .NET 10 runs all of ExecuteAsync on the
    // thread pool after StartAsync returns, so a timer made there would start at a moment nothing can know.
    private readonly PeriodicTimer _timer = new(Period, time);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (await _timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<DataSourceIssueJob>().ExecuteAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Data source issue scan failed; the next scan, in {Period}, retries it", Period);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    public override void Dispose()
    {
        _timer.Dispose();
        base.Dispose();
    }
}
