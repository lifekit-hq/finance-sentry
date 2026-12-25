namespace FinanceSentry.Infrastructure.Fx;

using FinanceSentry.Core.Utils;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

/// <summary>
/// Runs <see cref="ExchangeRateRefreshJob"/> in a process without Hangfire, such as the MCP host, where the API's scheduled
/// refresh never reaches: without it that process converts on <see cref="CurrencyConverter"/>'s four-currency seed, and a
/// filer reporting in CAD reads as an unknown currency. The first refresh finishes inside <see cref="StartAsync"/>, before
/// the services registered after this one start, so a stdio session's first call already reads live rates; the feed
/// client's own timeout bounds that wait. A failed refresh keeps the table in force and never stops the host; the next
/// one, a <see cref="Period"/> later, is its retry.
/// </summary>
public sealed class ExchangeRateRefreshService(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<ExchangeRateRefreshService> logger) : BackgroundService
{
    /// <summary>The period of the API's daily refresh.</summary>
    public static readonly TimeSpan Period = TimeSpan.FromDays(1);

    // Made with the service, so the second refresh is one Period after the host starts: .NET 10 runs all of ExecuteAsync
    // on the thread pool after StartAsync returns, so a timer made there would start at a moment nothing can know.
    private readonly PeriodicTimer _timer = new(Period, time);

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await RefreshAsync(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (await _timer.WaitForNextTickAsync(stoppingToken))
                await RefreshAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task RefreshAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ExchangeRateRefreshJob>().RunAsync(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Exchange rate refresh failed; the next one, in {Period}, retries it", Period);
        }
    }

    public override void Dispose()
    {
        _timer.Dispose();
        base.Dispose();
    }
}
