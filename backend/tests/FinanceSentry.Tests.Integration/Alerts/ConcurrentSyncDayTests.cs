namespace FinanceSentry.Tests.Integration.Alerts;

using FinanceSentry.Core.Connections;
using FinanceSentry.Infrastructure.Connections;
using FinanceSentry.Modules.Alerts.Infrastructure.Persistence;
using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Tests.Integration.Errors;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;

/// <summary>
/// A Monobank connect enqueues one sync job per account, and the Hangfire server runs two workers, so the two accounts
/// of one connection finish together. Each account's success also records its connection's success, so both fold the
/// connection's day at once against the unique subject-day index. The nightly sandbox sync fails on any Error log, and
/// a refused duplicate insert is logged at Error by EF Core even when the fold then succeeds, so this runs on a real
/// Postgres: the in-memory provider enforces no unique index.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ConcurrentSyncDayTests : IAsyncLifetime
{
    // Each round is one day on which both accounts sync together; one round can miss the overlap by chance.
    private const int Rounds = 10;

    private static readonly DateTimeOffset Dec1 = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly Guid _owner = Guid.NewGuid();
    private readonly FakeTimeProvider _time = new(Dec1);
    private readonly CapturingLoggerProvider _logs = new();
    private TestDatabase? _database;
    private ServiceProvider? _services;

    public async Task InitializeAsync()
    {
        _database = await PostgresServer.Postgres14.ReserveDatabaseAsync();

        // Migrated outside the captured logs: creating the database logs its own Error while probing for it.
        await using (var migrating = new AlertsDbContext(
            new DbContextOptionsBuilder<AlertsDbContext>().UseNpgsql(_database.ConnectionString).Options,
            new FixedCurrentUser(null)))
        {
            await migrating.Database.MigrateAsync();
        }

        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Trace).AddProvider(_logs));
        services.AddSingleton<FinanceSentry.Core.Auth.ICurrentUser>(new FixedCurrentUser(null));
        services.AddDbContext<AlertsDbContext>(o => o.UseNpgsql(_database.ConnectionString));
        _services = services.BuildServiceProvider();
    }

    public async Task DisposeAsync()
    {
        if (_services is not null)
            await _services.DisposeAsync();
        if (_database is not null)
            await _database.DisposeAsync();
    }

    [DockerRequiredFact]
    public async Task TwoAccountsOfOneConnectionSyncedAtOnce_FoldTheConnectionsDayOnce_AndLogNoError()
    {
        var services = _services!;
        var shadow = new ConnectionHealthShadowRecorder(
            Mock.Of<IOptionsMonitor<ConnectionHealthOptions>>(m => m.CurrentValue == new ConnectionHealthOptions()),
            Mock.Of<IOptionsMonitor<ConnectionHealthSourceOptions>>(
                m => m.Get(It.IsAny<string?>()) == new ConnectionHealthSourceOptions()),
            _time,
            services.GetRequiredService<ILogger<ConnectionHealthShadowRecorder>>(),
            [new SyncDayRecorder(services.GetRequiredService<IServiceScopeFactory>())]);
        var connection = new ConnectionHealthSubject("monobank", nameof(MonobankCredential), Guid.NewGuid(), _owner);
        var black = new ConnectionHealthSubject(
            "monobank", nameof(BankAccount), Guid.NewGuid(), _owner, ConnectionId: connection.Id);
        var white = black with { Id = Guid.NewGuid() };

        // In BankConnectionHealth.RecordSyncSuccessAsync's order: the account's success, then its connection's.
        async Task AccountSynced(ConnectionHealthSubject account)
        {
            await shadow.RecordSuccessAsync(account, new ConnectionHealth(), (_, _) => Task.CompletedTask);
            await shadow.RecordSuccessAsync(connection, new ConnectionHealth(), (_, _) => Task.CompletedTask);
        }

        for (var round = 0; round < Rounds; round++)
        {
            await Task.WhenAll(AccountSynced(black), AccountSynced(white));
            _time.Advance(TimeSpan.FromDays(1));
        }

        _logs.Snapshot().Where(l => l.Level >= LogLevel.Error).Select(l => $"{l.Category}: {l.Message}")
            .Should().BeEmpty();

        await using var scope = services.CreateAsyncScope();
        var days = await scope.ServiceProvider.GetRequiredService<AlertsDbContext>().SyncDays
            .IgnoreQueryFilters()
            .Where(d => d.SubjectId == connection.Id)
            .ToListAsync();
        days.Should().HaveCount(Rounds).And.OnlyContain(d => d.Succeeded);
    }
}
