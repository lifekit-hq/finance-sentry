namespace FinanceSentry.Infrastructure.Persistence;

using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

/// <summary>
/// Does once, as the host starts, the work each database context otherwise leaves to the first request that uses it
/// after a restart: build and validate its model, then open a connection and run one query through EF Core's query
/// pipeline. A host that migrates at start-up, such as the API, has built every model by the time it serves; one that
/// does not, such as the MCP host, made its first session wait 3-4 s and each first read 1-5 s, against 50-400 ms once
/// warm. It runs after the host has started serving, so a request that arrives meanwhile is answered, reusing what is
/// already built. A context that fails is logged and left to its first request, as before; <see cref="Completion"/>
/// ends once every context has been tried.
/// </summary>
public sealed class DbContextWarmup(
    IServiceScopeFactory scopes, DbContextWarmupTargets targets, ILogger<DbContextWarmup> logger) : BackgroundService
{
    // Scalar SQL queries read the column named Value.
    private const string ProbeSql = "SELECT 1 AS \"Value\"";

    private readonly TaskCompletionSource<IReadOnlyList<DbContextWarmupResult>> _completion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>One result per context, in registration order, once each has been tried.</summary>
    public Task<IReadOnlyList<DbContextWarmupResult>> Completion => _completion.Task;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var started = Stopwatch.GetTimestamp();
        var results = new List<DbContextWarmupResult>(targets.ContextTypes.Count);
        try
        {
            foreach (var contextType in targets.ContextTypes)
                results.Add(await WarmAsync(contextType, stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            _completion.TrySetCanceled(stoppingToken);
            return;
        }

        logger.LogInformation(
            "Warmed {Warmed} of {Count} database contexts in {ElapsedMs} ms",
            results.Count(r => r.Error is null), results.Count, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        _completion.TrySetResult(results);
    }

    private async Task<DbContextWarmupResult> WarmAsync(Type contextType, CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        var modelBuilt = false;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var context = (DbContext)scope.ServiceProvider.GetRequiredService(contextType);
            _ = context.Model;
            modelBuilt = true;

            if (context.Database.IsRelational())
                _ = await context.Database.SqlQueryRaw<int>(ProbeSql).ToListAsync(ct);

            return new DbContextWarmupResult(contextType, modelBuilt, null, Stopwatch.GetElapsedTime(started));
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Warm-up of {Context} failed; its first request does what is left", contextType.Name);
            return new DbContextWarmupResult(contextType, modelBuilt, ex, Stopwatch.GetElapsedTime(started));
        }
    }
}
