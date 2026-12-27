namespace FinanceSentry.Infrastructure.Persistence;

using Microsoft.Extensions.Diagnostics.HealthChecks;

/// <summary>
/// Readiness check named <see cref="Name"/>: Degraded while <see cref="DbContextWarmup"/> is still warming, Healthy once
/// it has tried every context. Degraded, not Unhealthy: the host answers calls meanwhile, only slower, and readiness
/// probes judge by status code (Degraded answers 200), so a deploy's one-time probe cannot fail on a warm-up still
/// running. A context that failed to warm keeps it Healthy and is named in the description: that context's first
/// request does the work, as it did before the warm-up existed, and the <c>database</c> check already reports an
/// unreachable database.
/// </summary>
public sealed class DbContextWarmupHealthCheck(DbContextWarmup warmup) : IHealthCheck
{
    public const string Name = "warmup";

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!warmup.Completion.IsCompletedSuccessfully)
            return Task.FromResult(HealthCheckResult.Degraded("Warming the database contexts after start-up; calls are answered meanwhile."));

        var failed = warmup.Completion.Result.Where(r => r.Error is not null).Select(r => r.ContextType.Name).ToList();
        return Task.FromResult(failed.Count == 0
            ? HealthCheckResult.Healthy("Every database context was warmed at start-up.")
            : HealthCheckResult.Healthy($"Not warmed at start-up, so built on first use: {string.Join(", ", failed)}."));
    }
}
