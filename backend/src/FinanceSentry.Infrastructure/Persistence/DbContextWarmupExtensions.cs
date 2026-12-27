namespace FinanceSentry.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

public static class DbContextWarmupExtensions
{
    /// <summary>
    /// Registers <see cref="DbContextWarmup"/> for every database context registered so far, so call it after the
    /// modules have registered theirs, and its readiness check under <paramref name="healthCheckTags"/>.
    /// </summary>
    public static IServiceCollection AddDbContextWarmup(this IServiceCollection services, params string[] healthCheckTags)
    {
        var contextTypes = services
            .Select(d => d.ServiceType)
            .Where(t => t.IsSubclassOf(typeof(DbContext)) && !t.IsAbstract)
            .Distinct()
            .ToList();

        services.AddSingleton(new DbContextWarmupTargets(contextTypes));
        services.AddSingleton<DbContextWarmup>();
        services.AddHostedService(sp => sp.GetRequiredService<DbContextWarmup>());
        services.AddHealthChecks().AddCheck<DbContextWarmupHealthCheck>(DbContextWarmupHealthCheck.Name, tags: healthCheckTags);
        return services;
    }
}
