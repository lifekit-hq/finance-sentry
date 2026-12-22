namespace FinanceSentry.Tests.Integration.Alerts;

using FinanceSentry.Modules.Alerts.Domain;
using FinanceSentry.Modules.Alerts.Infrastructure.Persistence;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

/// <summary>
/// The owner's rule that a data change counts as undoable only once its undo has run: the sync-days
/// migration is rolled back and applied again against a real Postgres, beside an alert that must survive it.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SyncDaysMigrationTests : IAsyncLifetime
{
    private const string BeforeSyncDays = "20261113090000_M008_AlertDedupKey";

    private TestDatabase? _database;

    public async Task InitializeAsync() =>
        _database = await PostgresServer.Postgres16.ReserveDatabaseAsync();

    public async Task DisposeAsync()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    private AlertsDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AlertsDbContext>().UseNpgsql(_database!.ConnectionString).Options,
            new FixedCurrentUser(null));

    [DockerRequiredFact]
    public async Task UndoDropsOnlyTheSyncDaysTable_AndItCanBeAppliedAgain()
    {
        await using var context = CreateContext();
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync();
        context.Alerts.Add(new Alert
        {
            UserId = Guid.NewGuid(),
            Type = AlertType.LowBalance,
            Severity = AlertSeverity.Warning,
            Title = "Low balance",
            Message = "Checking is below 100 EUR",
            ReferenceId = Guid.NewGuid(),
            CreatedAt = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero),
        });
        await context.SaveChangesAsync();

        await migrator.MigrateAsync(BeforeSyncDays);

        (await TableExistsAsync(context)).Should().BeFalse();
        (await context.Alerts.IgnoreQueryFilters().CountAsync()).Should().Be(1);

        await migrator.MigrateAsync();

        (await TableExistsAsync(context)).Should().BeTrue();
    }

    private static async Task<bool> TableExistsAsync(DbContext context) =>
        await context.Database
            .SqlQueryRaw<bool>("""SELECT to_regclass('alerts.sync_days') IS NOT NULL AS "Value" """)
            .SingleAsync();
}
