namespace FinanceSentry.Tests.Unit.Persistence;

using FinanceSentry.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Xunit;

/// <summary>
/// <see cref="DbContextWarmup"/>'s order against the host it runs in. The warm-up exists so the MCP host's first calls
/// after a restart answer as fast as later ones; it must not instead keep the host from serving while it builds, and
/// readiness must not report the host warm before it is. The context here holds its model build until the test lets go.
/// </summary>
public sealed class DbContextWarmupTests
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(30);

    // Bounds the hold, so a warm-up that holds up the host's start ends this test, failing, instead of hanging it.
    private static readonly TimeSpan HoldLimit = TimeSpan.FromMinutes(2);

    [Fact]
    public async Task HostStartsWhileAContextIsStillWarming_AndReadinessReportsDegradedUntilTheWarmupEnds()
    {
        using var gate = new ModelBuildGate();
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(gate);
        // A fresh internal service provider per host: EF Core otherwise reuses a model built by an earlier host.
        builder.Services.AddDbContext<HeldModelContext>(o => o
            .UseInMemoryDatabase(nameof(DbContextWarmupTests))
            .EnableServiceProviderCaching(false));
        builder.Services.AddDbContextWarmup("ready");
        using var app = builder.Build();
        var warmup = app.Services.GetRequiredService<DbContextWarmup>();
        var health = app.Services.GetRequiredService<HealthCheckService>();

        await app.StartAsync().WaitAsync(Budget);
        await gate.Entered.WaitAsync(Budget);

        (await health.CheckHealthAsync()).Entries[DbContextWarmupHealthCheck.Name].Status.Should().Be(HealthStatus.Degraded);
        warmup.Completion.IsCompleted.Should().BeFalse();

        gate.Release();
        var results = await warmup.Completion.WaitAsync(Budget);

        results.Should().ContainSingle().Which.Should().Match<DbContextWarmupResult>(r =>
            r.ContextType == typeof(HeldModelContext) && r.ModelBuilt && r.Error == null);
        (await health.CheckHealthAsync()).Entries[DbContextWarmupHealthCheck.Name].Status.Should().Be(HealthStatus.Healthy);
        await app.StopAsync();
    }

    public sealed class ModelBuildGate : IDisposable
    {
        private readonly ManualResetEventSlim _released = new();

        public SemaphoreSlim Entered { get; } = new(0);

        public void Hold()
        {
            Entered.Release();
            _released.Wait(HoldLimit);
        }

        public void Release() => _released.Set();

        public void Dispose()
        {
            _released.Set();
            _released.Dispose();
            Entered.Dispose();
        }
    }

    public sealed class HeldModelContext(DbContextOptions<HeldModelContext> options, ModelBuildGate gate) : DbContext(options)
    {
        public DbSet<Row> Rows => Set<Row>();

        protected override void OnModelCreating(ModelBuilder modelBuilder) => gate.Hold();
    }

    public sealed class Row
    {
        public int Id { get; set; }
    }
}
