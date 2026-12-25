namespace FinanceSentry.Tests.Unit.BankSync.Commands;

using FinanceSentry.Core.Connections;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Infrastructure.Encryption;
using FinanceSentry.Modules.BankSync.Application.Commands;
using FinanceSentry.Modules.BankSync.Application.Connections;
using FinanceSentry.Modules.BankSync.Application.Services;
using FinanceSentry.Modules.BankSync.Application.Services.CategoryMapping;
using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Modules.BankSync.Domain.Repositories;
using FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;
using FinanceSentry.Tests.Unit.BankSync.EnableBanking;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

/// <summary>
/// Intent (review of FIS-28): finalizing the Enable Banking consent imports only the credit card, because the consent
/// also lists the current account TrueLayer already reads, and never moves another person's account. The card carries
/// an identification hash of the length Enable Banking documents, and is stored and found under the id made from it.
/// </summary>
public class FinalizeEnableBankingConnectTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private const string CardHash = EnableBankingFixtures.DocumentedIdentificationHash;
    private const string StoredCardId = EnableBankingFixtures.DocumentedHashStoredId;

    private static readonly EnableBankingSession Session = new(
        "session-1",
        [
            new EnableBankingAccount("uid-current", "hash-current", "CACC", "Revolut", "EUR", "IE00REVO00000000000000", null),
            new EnableBankingAccount("uid-card", CardHash, EnableBankingAdapter.CardAccountType, "Revolut Credit Card", "EUR", null, null),
        ],
        new DateTime(2027, 6, 19, 0, 0, 0, DateTimeKind.Utc));

    private sealed record Harness(
        FinalizeEnableBankingConnectCommandHandler Sut,
        Mock<IBankAccountRepository> Accounts,
        EnableBankingConnection Connection,
        Mock<ISyncDayRecorder> Recorder,
        Mock<IEnableBankingClient> Client);

    private static Harness Build(EnableBankingSession session, BankAccount? existingCard = null)
    {
        var connection = new EnableBankingConnection(Owner, "Revolut", "Revolut", "ref-1");
        var client = new Mock<IEnableBankingClient>();
        client.Setup(c => c.CreateSessionAsync("code", It.IsAny<CancellationToken>())).ReturnsAsync(session);
        client.Setup(c => c.GetBalancesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new EnableBankingBalance("ITAV", -125m, "EUR")]);
        var adapter = new EnableBankingAdapter(client.Object, Mock.Of<ITransactionCategorizer>(), Mock.Of<IActiveSubscriptionsReader>());

        var connections = new Mock<IEnableBankingConnectionRepository>();
        connections.Setup(r => r.GetByUserAndReferenceAsync(Owner, "ref-1", It.IsAny<CancellationToken>())).ReturnsAsync(connection);
        var encryption = new Mock<ICredentialEncryptionService>();
        encryption.Setup(e => e.Encrypt(It.IsAny<string>())).Returns(new EncryptionResult([1], [2], [3], 1));
        var accounts = new Mock<IBankAccountRepository>();
        accounts.Setup(r => r.GetByExternalAccountIdUnscopedAsync(StoredCardId, It.IsAny<CancellationToken>())).ReturnsAsync(() => existingCard!);
        accounts.Setup(r => r.AddAsync(It.IsAny<BankAccount>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((BankAccount a, CancellationToken _) => a);
        var sync = new Mock<IScheduledSyncService>();
        sync.Setup(s => s.PerformFullSyncAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>(), It.IsAny<string?>()))
            .ReturnsAsync(new SyncResult(true, 0, 0, null, null));

        var recorder = new Mock<ISyncDayRecorder>();
        var sut = new FinalizeEnableBankingConnectCommandHandler(
            client.Object, adapter, connections.Object, encryption.Object, accounts.Object, sync.Object,
            Mock.Of<IBankConnectionHealth>(), TimeProvider.System, NullLogger<FinalizeEnableBankingConnectCommandHandler>.Instance,
            [recorder.Object]);
        return new Harness(sut, accounts, connection, recorder, client);
    }

    private static BankAccount CardOf(Guid userId) => new(
        userId, StoredCardId, "Revolut", "credit", "1234", string.Empty, "EUR", userId, EnableBankingAdapter.Name);

    [Fact]
    public async Task Finalize_ImportsOnlyTheCardAndNotTheCurrentAccount()
    {
        var h = Build(Session);

        var result = await h.Sut.Handle(new FinalizeEnableBankingConnectCommand(Owner, "ref-1", "code"), CancellationToken.None);

        Assert.Equal(1, result.AccountsConnected);
        h.Accounts.Verify(r => r.AddAsync(
            It.Is<BankAccount>(a => a.ExternalAccountId == StoredCardId && a.AccountType == "credit" && a.CurrentBalance == 125m),
            It.IsAny<CancellationToken>()), Times.Once);
        h.Accounts.Verify(r => r.AddAsync(It.IsAny<BankAccount>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    // Intent (FIS-68): the finalize call carries the signed-in person, and only a consent that person started finishes;
    // another person's approval is refused before its code is spent, so nothing is read or stored.
    [Fact]
    public async Task Finalize_RefusesAConsentAnotherPersonStartedWithoutSpendingItsCode()
    {
        var h = Build(Session);

        var ex = await Assert.ThrowsAsync<EnableBankingException>(
            () => h.Sut.Handle(new FinalizeEnableBankingConnectCommand(Guid.NewGuid(), "ref-1", "code"), CancellationToken.None));

        Assert.Equal("ENABLEBANKING_CONNECTION_NOT_FOUND", ex.ErrorCode);
        Assert.Equal(404, ex.StatusCode);
        h.Client.Verify(c => c.CreateSessionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        h.Accounts.Verify(r => r.AddAsync(It.IsAny<BankAccount>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal("CREATED", h.Connection.Status);
    }

    [Fact]
    public async Task Finalize_RefusesAnApprovalThatHoldsNoCard()
    {
        var h = Build(Session with { Accounts = [Session.Accounts[0]] });

        var ex = await Assert.ThrowsAsync<EnableBankingException>(
            () => h.Sut.Handle(new FinalizeEnableBankingConnectCommand(Owner, "ref-1", "code"), CancellationToken.None));

        Assert.Equal("ENABLEBANKING_NO_CARD", ex.ErrorCode);
        h.Accounts.Verify(r => r.AddAsync(It.IsAny<BankAccount>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Finalize_NeverMovesAnotherPersonsCardToThisConnection()
    {
        var h = Build(Session, CardOf(Guid.NewGuid()));

        var ex = await Assert.ThrowsAsync<EnableBankingException>(
            () => h.Sut.Handle(new FinalizeEnableBankingConnectCommand(Owner, "ref-1", "code"), CancellationToken.None));

        Assert.Equal("ENABLEBANKING_ACCOUNT_LINKED_ELSEWHERE", ex.ErrorCode);
        h.Accounts.Verify(r => r.UpdateAsync(It.IsAny<BankAccount>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Finalize_ARenewalPointsTheSameCardAtTheNewConnectionWithoutAddingOne()
    {
        var existing = CardOf(Owner);
        var h = Build(Session, existing);

        await h.Sut.Handle(new FinalizeEnableBankingConnectCommand(Owner, "ref-1", "code"), CancellationToken.None);

        Assert.Equal(h.Connection.Id, existing.EnableBankingConnectionId);
        h.Accounts.Verify(r => r.AddAsync(It.IsAny<BankAccount>(), It.IsAny<CancellationToken>()), Times.Never);
        h.Accounts.Verify(r => r.UpdateAsync(existing, It.IsAny<CancellationToken>()), Times.Once);
    }

    // Intent (review of FIS-28, VISION.md Done measure 1): an owner's renewal ends the card's sync streak unless
    // the consent it leaves was warned about, so the reconnect is recorded with the consent being left.
    [Fact]
    public async Task Finalize_ARenewalRecordsTheReconnectWithTheConsentItLeaves()
    {
        var existing = CardOf(Owner);
        var previous = Guid.NewGuid();
        existing.MarkReconnectedEnableBanking(previous, 0m);
        var h = Build(Session, existing);

        await h.Sut.Handle(new FinalizeEnableBankingConnectCommand(Owner, "ref-1", "code"), CancellationToken.None);

        h.Recorder.Verify(r => r.RecordReconnectAsync(
            Owner, existing.Id, previous, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Finalize_AFirstLinkRecordsNoReconnect()
    {
        var h = Build(Session);

        await h.Sut.Handle(new FinalizeEnableBankingConnectCommand(Owner, "ref-1", "code"), CancellationToken.None);

        h.Recorder.Verify(r => r.RecordReconnectAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
