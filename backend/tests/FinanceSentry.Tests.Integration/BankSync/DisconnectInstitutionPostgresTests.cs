namespace FinanceSentry.Tests.Integration.BankSync;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.BankSync.Application.Commands;
using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Modules.BankSync.Infrastructure.Persistence;
using FinanceSentry.Modules.BankSync.Infrastructure.Persistence.Repositories;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

/// <summary>
/// Removing a bank link through the institution disconnect, against a real Postgres-backed
/// <see cref="BankSyncDbContext"/> shared by the real repositories, as in the request scope. Reported as
/// tracker issues 16 and 17 (finance-sentry-api): removing a TrueLayer link whose one account had six months
/// of history ran past the command timeout, and the link stayed.
/// </summary>
[Trait("Category", "Integration")]
public sealed class DisconnectInstitutionPostgresTests : IAsyncLifetime
{
    // The account under the link whose removal failed on production, as counted there.
    private const int TransactionCount = 457;
    private const int SyncJobCount = 4266;

    // A sixth of the production default (30 s). The removal must not depend on how long the account's
    // history is; loading that history to delete it is what ran past the production timeout.
    private const int CommandTimeoutSeconds = 5;

    private readonly Guid _userId = Guid.NewGuid();
    private TestDatabase? _database;

    public async Task InitializeAsync()
    {
        _database = await PostgresServer.Postgres16.CreateDatabaseAsync();
        await using var setup = CreateContext(null);
        await setup.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    private BankSyncDbContext CreateContext(Guid? actingUser) =>
        new(new DbContextOptionsBuilder<BankSyncDbContext>()
                .UseNpgsql(_database!.ConnectionString, o => o.CommandTimeout(CommandTimeoutSeconds)).Options,
            new FixedCurrentUser(actingUser));

    private async Task<(TrueLayerConnection Connection, BankAccount Account)> SeedLinkWithHistoryAsync()
    {
        var connection = new TrueLayerConnection(_userId, "ob-revolut-ie", "Revolut", $"ref-{Guid.NewGuid():N}");
        connection.SetRefreshToken([1], [2], [3], 1);
        connection.MarkLinked(DateTime.UtcNow.AddDays(60));

        var account = new BankAccount(_userId, $"ext-{Guid.NewGuid():N}", "REVOLUT-IE", "checking", "1234", "Owner",
            "EUR", _userId, "truelayer")
        {
            TrueLayerConnectionId = connection.Id,
        };

        var start = new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc);
        var transactions = Enumerable.Range(0, TransactionCount)
            .Select(i => new Transaction(account.Id, _userId, -12.5m, start.AddHours(i * 9), "card payment", $"hash-{i}")
            {
                PostedDate = start.AddHours(i * 9),
                TransactionType = "debit",
            });
        var syncJobs = Enumerable.Range(0, SyncJobCount)
            .Select(_ => new SyncJob(account.Id, _userId) { Status = "success" });

        await using var seed = CreateContext(null);
        seed.Add(connection);
        seed.Add(account);
        seed.AddRange(transactions);
        seed.AddRange(syncJobs);
        await seed.SaveChangesAsync();
        return (connection, account);
    }

    [DockerRequiredFact]
    public async Task Removing_a_link_whose_account_holds_months_of_history_removes_the_link_and_its_history()
    {
        var (connection, account) = await SeedLinkWithHistoryAsync();

        await using (var ctx = CreateContext(_userId))
        {
            var handler = new DisconnectInstitutionCommandHandler(
                new BankAccountRepository(ctx),
                new MonobankCredentialRepository(ctx),
                new TrueLayerConnectionRepository(ctx),
                new EnableBankingConnectionRepository(ctx),
                Mock.Of<IAlertGeneratorService>(),
                Mock.Of<IRecurringJobManager>());

            var result = await handler.Handle(
                new DisconnectInstitutionCommand(_userId, "truelayer", connection.Id), CancellationToken.None);

            result.RemovedAccounts.Should().Be(1);
        }

        await using var read = CreateContext(null);
        (await read.TrueLayerConnections.IgnoreQueryFilters().AnyAsync(c => c.Id == connection.Id)).Should().BeFalse();
        (await read.BankAccounts.IgnoreQueryFilters().AnyAsync(a => a.Id == account.Id)).Should().BeFalse();
        (await read.Transactions.IgnoreQueryFilters().CountAsync(t => t.AccountId == account.Id)).Should().Be(0);
        (await read.SyncJobs.IgnoreQueryFilters().CountAsync(s => s.AccountId == account.Id)).Should().Be(0);
    }
}
