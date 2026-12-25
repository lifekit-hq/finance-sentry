namespace FinanceSentry.Tests.Integration.BankSync;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Infrastructure.Encryption;
using FinanceSentry.Modules.BankSync.Application.Commands;
using FinanceSentry.Modules.BankSync.Application.Connections;
using FinanceSentry.Modules.BankSync.Application.Services;
using FinanceSentry.Modules.BankSync.Application.Services.CategoryMapping;
using FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;
using FinanceSentry.Modules.BankSync.Infrastructure.Persistence;
using FinanceSentry.Modules.BankSync.Infrastructure.Persistence.Repositories;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

/// <summary>
/// Intent (the owner's Revolut card link from Safari): Postgres refused the card's insert, because Enable Banking's
/// identification hash is longer than the 64-character account id column. With a hash of the documented length, the
/// link stores the card and a re-approval finds the same row. Each step runs on its own DbContext as the signed-in
/// person, as each request does: the connect call and the app's finalize call after the bank's callback. Real Postgres.
/// </summary>
[Trait("Category", "Integration")]
public sealed class EnableBankingCardLinkPostgresTests : IAsyncLifetime
{
    // The identification hash in Enable Banking's own API example (enablebanking.com/accounts-api), 97 characters.
    private const string IdentificationHash =
        "WwpbCiJhY2NvdW50IiwKImFjY291bnRfaWQiLAoiaWJhbiIKXQpd.E8GzhnnsFC7K+4e3YMYYKpyM83Zx6toXrjgcvPP/Lqc=";

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Mock<IEnableBankingClient> _client = new();
    private TestDatabase? _database;

    public async Task InitializeAsync()
    {
        _database = await PostgresServer.Postgres14.CreateDatabaseAsync();
        await using var setup = CreateContext(signedIn: null);
        await setup.Database.EnsureCreatedAsync();

        _client.Setup(c => c.StartAuthAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("https://tilisy.enablebanking.com/welcome");
        _client.Setup(c => c.CreateSessionAsync("code-1", It.IsAny<CancellationToken>())).ReturnsAsync(SessionWithCard("session-1", "uid-card-1"));
        _client.Setup(c => c.CreateSessionAsync("code-2", It.IsAny<CancellationToken>())).ReturnsAsync(SessionWithCard("session-2", "uid-card-2"));
        _client.Setup(c => c.GetBalancesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new EnableBankingBalance("ITAV", -125m, "EUR")]);
    }

    public async Task DisposeAsync()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    private static EnableBankingSession SessionWithCard(string sessionId, string uid) => new(
        sessionId,
        [new EnableBankingAccount(uid, IdentificationHash, EnableBankingAdapter.CardAccountType, "Revolut Credit Card", "EUR", null, null)],
        new DateTime(2027, 6, 19, 0, 0, 0, DateTimeKind.Utc));

    private BankSyncDbContext CreateContext(Guid? signedIn) =>
        new(new DbContextOptionsBuilder<BankSyncDbContext>().UseNpgsql(_database!.ConnectionString).Options,
            new FixedCurrentUser(signedIn));

    private async Task<string> BeginAsync()
    {
        await using var context = CreateContext(_userId);
        var handler = new BeginEnableBankingConnectCommandHandler(
            _client.Object, new EnableBankingConnectionRepository(context), Options.Create(new EnableBankingOptions()),
            TimeProvider.System);
        return (await handler.Handle(new BeginEnableBankingConnectCommand(_userId), CancellationToken.None)).Reference;
    }

    private async Task<FinalizeEnableBankingConnectResult> FinalizeAsync(string reference, string code)
    {
        await using var context = CreateContext(_userId);
        var encryption = new Mock<ICredentialEncryptionService>();
        encryption.Setup(e => e.Encrypt(It.IsAny<string>())).Returns(new EncryptionResult([1], [2], [3], 1));
        var sync = new Mock<IScheduledSyncService>();
        sync.Setup(s => s.PerformFullSyncAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>(), It.IsAny<string?>()))
            .ReturnsAsync(new SyncResult(true, 0, 0, null, null));
        var handler = new FinalizeEnableBankingConnectCommandHandler(
            _client.Object,
            new EnableBankingAdapter(_client.Object, Mock.Of<ITransactionCategorizer>(), Mock.Of<IActiveSubscriptionsReader>()),
            new EnableBankingConnectionRepository(context), encryption.Object, new BankAccountRepository(context), sync.Object,
            Mock.Of<IBankConnectionHealth>(), TimeProvider.System, NullLogger<FinalizeEnableBankingConnectCommandHandler>.Instance);
        return await handler.Handle(new FinalizeEnableBankingConnectCommand(_userId, reference, code), CancellationToken.None);
    }

    [DockerRequiredFact]
    public async Task A_card_with_a_documented_length_hash_is_stored_and_a_reapproval_finds_the_same_row()
    {
        var linked = await FinalizeAsync(await BeginAsync(), "code-1");
        var renewed = await FinalizeAsync(await BeginAsync(), "code-2");

        await using var read = CreateContext(signedIn: null);
        var cards = await read.BankAccounts.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(a => a.UserId == _userId).ToListAsync();
        var connection = await read.EnableBankingConnections.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .SingleAsync(c => c.UserId == _userId);

        var card = cards.Should().ContainSingle().Which;
        linked.CreatedAccountIds.Should().Equal(card.Id);
        renewed.CreatedAccountIds.Should().Equal(card.Id);
        card.Provider.Should().Be(EnableBankingAdapter.Name);
        card.CurrentBalance.Should().Be(125m);
        card.EnableBankingConnectionId.Should().Be(connection.Id);
        connection.Status.Should().Be("LINKED");
    }
}
