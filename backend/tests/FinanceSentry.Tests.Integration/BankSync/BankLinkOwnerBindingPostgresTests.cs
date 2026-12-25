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
using FinanceSentry.Modules.BankSync.Infrastructure.TrueLayer;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

/// <summary>
/// Intent (FIS-68): a bank link finishes through the signed-in app's finalize call, in whichever browser the bank returns
/// to, instead of only in the browser holding the state cookie set at Connect. The protection that cookie gave stays: a
/// consent another person started is refused, with nothing stored and the bank's code unspent, and its owner can still
/// finish it. Each step runs on its own DbContext as the person signed in for it, as each request does. Real Postgres.
/// </summary>
[Trait("Category", "Integration")]
public sealed class BankLinkOwnerBindingPostgresTests : IAsyncLifetime
{
    private const string OwnersCode = "owners-code";

    private readonly Guid _owner = Guid.NewGuid();
    private readonly Guid _otherPerson = Guid.NewGuid();
    private readonly Mock<IEnableBankingClient> _enableBanking = new();
    private readonly Mock<ITrueLayerClient> _trueLayer = new();
    private TestDatabase? _database;

    public async Task InitializeAsync()
    {
        _database = await PostgresServer.Postgres14.CreateDatabaseAsync();
        await using var setup = CreateContext(signedIn: null);
        await setup.Database.EnsureCreatedAsync();

        _enableBanking.Setup(c => c.StartAuthAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("https://tilisy.enablebanking.com/welcome");
        _enableBanking.Setup(c => c.CreateSessionAsync(OwnersCode, It.IsAny<CancellationToken>())).ReturnsAsync(new EnableBankingSession(
            "session-1",
            [new EnableBankingAccount("uid-card", "hash-card", EnableBankingAdapter.CardAccountType, "Revolut Credit Card", "EUR", null, null)],
            new DateTime(2027, 6, 19, 0, 0, 0, DateTimeKind.Utc)));
        _enableBanking.Setup(c => c.GetBalancesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new EnableBankingBalance("ITAV", -125m, "EUR")]);

        _trueLayer.Setup(c => c.BuildAuthLink(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns("https://auth.truelayer.com/");
        _trueLayer.Setup(c => c.ExchangeCodeAsync(OwnersCode, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrueLayerTokenSet("access-token", "refresh-token", 3600));
        _trueLayer.Setup(c => c.ListAccountsAsync("access-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new TrueLayerAccountInfo("tl-current", "Current", "EUR", "AIB", "checking", null, "1234")]);
        _trueLayer.Setup(c => c.ListCardsAsync("access-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<TrueLayerAccountInfo>());
    }

    public async Task DisposeAsync()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    [DockerRequiredFact]
    public async Task An_Enable_Banking_consent_another_person_started_is_refused_and_its_owner_still_finishes_it()
    {
        var reference = await BeginEnableBankingAsync(_owner);

        var refused = () => FinalizeEnableBankingAsync(_otherPerson, reference);

        (await refused.Should().ThrowAsync<EnableBankingException>()).Which.ErrorCode.Should().Be("ENABLEBANKING_CONNECTION_NOT_FOUND");
        _enableBanking.Verify(c => c.CreateSessionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        (await AccountsOfAnyoneAsync()).Should().BeEmpty();
        await using (var read = CreateContext(signedIn: null))
        {
            var pending = await read.EnableBankingConnections.IgnoreQueryFilters([OwnerQueryFilter.Name]).SingleAsync();
            pending.UserId.Should().Be(_owner);
            pending.Status.Should().Be("CREATED");
            pending.Reference.Should().Be(reference);
        }

        var linked = await FinalizeEnableBankingAsync(_owner, reference);

        linked.AccountsConnected.Should().Be(1);
        (await AccountsOfAnyoneAsync()).Should().ContainSingle().Which.UserId.Should().Be(_owner);
    }

    [DockerRequiredFact]
    public async Task A_TrueLayer_flow_another_person_started_is_refused_and_its_owner_still_finishes_it()
    {
        var reference = await BeginTrueLayerAsync(_owner);

        var refused = () => FinalizeTrueLayerAsync(_otherPerson, reference);

        (await refused.Should().ThrowAsync<TrueLayerException>()).Which.ErrorCode.Should().Be("TRUELAYER_CONNECTION_NOT_FOUND");
        _trueLayer.Verify(c => c.ExchangeCodeAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        (await AccountsOfAnyoneAsync()).Should().BeEmpty();
        await using (var read = CreateContext(signedIn: null))
        {
            var pending = await read.TrueLayerConnections.IgnoreQueryFilters([OwnerQueryFilter.Name]).SingleAsync();
            pending.UserId.Should().Be(_owner);
            pending.Status.Should().Be("CREATED");
        }

        var linked = await FinalizeTrueLayerAsync(_owner, reference);

        linked.AccountsConnected.Should().Be(1);
        (await AccountsOfAnyoneAsync()).Should().ContainSingle().Which.UserId.Should().Be(_owner);
    }

    private BankSyncDbContext CreateContext(Guid? signedIn) =>
        new(new DbContextOptionsBuilder<BankSyncDbContext>().UseNpgsql(_database!.ConnectionString).Options,
            new FixedCurrentUser(signedIn));

    private async Task<List<FinanceSentry.Modules.BankSync.Domain.BankAccount>> AccountsOfAnyoneAsync()
    {
        await using var read = CreateContext(signedIn: null);
        return await read.BankAccounts.IgnoreQueryFilters([OwnerQueryFilter.Name]).ToListAsync();
    }

    private async Task<string> BeginEnableBankingAsync(Guid signedIn)
    {
        await using var context = CreateContext(signedIn);
        var handler = new BeginEnableBankingConnectCommandHandler(
            _enableBanking.Object, new EnableBankingConnectionRepository(context), Options.Create(new EnableBankingOptions()),
            TimeProvider.System);
        return (await handler.Handle(new BeginEnableBankingConnectCommand(signedIn), CancellationToken.None)).Reference;
    }

    private async Task<FinalizeEnableBankingConnectResult> FinalizeEnableBankingAsync(Guid signedIn, string reference)
    {
        await using var context = CreateContext(signedIn);
        var handler = new FinalizeEnableBankingConnectCommandHandler(
            _enableBanking.Object,
            new EnableBankingAdapter(_enableBanking.Object, Mock.Of<ITransactionCategorizer>(), Mock.Of<IActiveSubscriptionsReader>()),
            new EnableBankingConnectionRepository(context), Encryption(), new BankAccountRepository(context), Sync(),
            Mock.Of<IBankConnectionHealth>(), TimeProvider.System, NullLogger<FinalizeEnableBankingConnectCommandHandler>.Instance);
        return await handler.Handle(new FinalizeEnableBankingConnectCommand(signedIn, reference, OwnersCode), CancellationToken.None);
    }

    private async Task<string> BeginTrueLayerAsync(Guid signedIn)
    {
        await using var context = CreateContext(signedIn);
        var handler = new BeginTrueLayerConnectCommandHandler(
            _trueLayer.Object, new TrueLayerConnectionRepository(context), Options.Create(new TrueLayerOptions()));
        return (await handler.Handle(new BeginTrueLayerConnectCommand(signedIn, "ob-aib", "AIB"), CancellationToken.None)).Reference;
    }

    private async Task<FinalizeTrueLayerConnectResult> FinalizeTrueLayerAsync(Guid signedIn, string reference)
    {
        await using var context = CreateContext(signedIn);
        var handler = new FinalizeTrueLayerConnectCommandHandler(
            _trueLayer.Object, new TrueLayerConnectionRepository(context), Encryption(), new BankAccountRepository(context), Sync(),
            Mock.Of<IBankConnectionHealth>(), Options.Create(new TrueLayerOptions()),
            NullLogger<FinalizeTrueLayerConnectCommandHandler>.Instance);
        return await handler.Handle(new FinalizeTrueLayerConnectCommand(signedIn, reference, OwnersCode), CancellationToken.None);
    }

    private static ICredentialEncryptionService Encryption()
    {
        var encryption = new Mock<ICredentialEncryptionService>();
        encryption.Setup(e => e.Encrypt(It.IsAny<string>())).Returns(new EncryptionResult([1], [2], [3], 1));
        return encryption.Object;
    }

    private static IScheduledSyncService Sync()
    {
        var sync = new Mock<IScheduledSyncService>();
        sync.Setup(s => s.PerformFullSyncAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>(), It.IsAny<string?>()))
            .ReturnsAsync(new SyncResult(true, 0, 0, null, null));
        return sync.Object;
    }
}
