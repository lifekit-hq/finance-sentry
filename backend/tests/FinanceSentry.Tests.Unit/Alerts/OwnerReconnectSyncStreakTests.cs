namespace FinanceSentry.Tests.Unit.Alerts;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Connections;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Infrastructure.Encryption;
using FinanceSentry.Modules.Alerts.Domain;
using FinanceSentry.Modules.Alerts.Infrastructure.Persistence;
using FinanceSentry.Modules.BankSync.Application.Commands;
using FinanceSentry.Modules.BankSync.Application.Connections;
using FinanceSentry.Modules.BankSync.Application.Services;
using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Modules.BankSync.Domain.Repositories;
using FinanceSentry.Modules.BankSync.Infrastructure.TrueLayer;
using FinanceSentry.Modules.BrokerageSync.Application.Connect;
using FinanceSentry.Modules.BrokerageSync.Application.Services;
using FinanceSentry.Modules.BrokerageSync.Domain;
using FinanceSentry.Modules.BrokerageSync.Domain.Repositories;
using FinanceSentry.Modules.BrokerageSync.Infrastructure.IBKR.Flex;
using FinanceSentry.Modules.BrokerageSync.Infrastructure.IBKR.OAuth;
using FinanceSentry.Modules.BrokerageSync.Infrastructure.Inzhur;
using FinanceSentry.Modules.CryptoSync.Application.Commands;
using FinanceSentry.Modules.CryptoSync.Application.Services;
using FinanceSentry.Modules.CryptoSync.Domain;
using FinanceSentry.Modules.CryptoSync.Domain.Interfaces;
using FinanceSentry.Modules.CryptoSync.Domain.Repositories;
using FinanceSentry.Tests.Unit.BrokerageSync.Inzhur;
using FluentAssertions;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;

/// <summary>
/// VISION.md, Done measure 1, and issue #1623: a manual reconnect resets the sync streak, a re-consent the owner was
/// warned about does not. Each reconnect path that keeps its rows (so the streak would otherwise go on under the same
/// id) runs for real against the real daily record: the subject synced 1..5 December, the owner reconnects it on
/// 6 December while it is healthy, and the streak is read on the day of the reconnect.
/// </summary>
public class OwnerReconnectSyncStreakTests
{
    private static readonly DateTimeOffset ReconnectedAt = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Dec1 = new(2026, 12, 1);

    private static readonly SyncStreak EndedByTheReconnect =
        new(0, 5, "owner_action:RECONNECT", new DateOnly(2026, 12, 6), Dec1, AwaitingOwner: true);

    private readonly Guid _user = Guid.NewGuid();
    private readonly FakeTimeProvider _time = new(ReconnectedAt);
    private readonly ServiceProvider _sp;
    private readonly SyncDayRecorder _recorder;

    public OwnerReconnectSyncStreakTests()
    {
        var db = Guid.NewGuid().ToString("N");
        var services = new ServiceCollection();
        services.AddDbContext<AlertsDbContext>(o => o.UseInMemoryDatabase(db));
        services.AddSingleton(Mock.Of<ICurrentUser>());
        _sp = services.BuildServiceProvider();
        _recorder = new SyncDayRecorder(_sp.GetRequiredService<IServiceScopeFactory>());
    }

    [Fact]
    public async Task TrueLayerAccountsMovedOntoANewConsent_EndTheirStreak()
    {
        var (finalize, account, _) = await TrueLayerReconnectAsync();

        await finalize.Handle(new FinalizeTrueLayerConnectCommand(_user, "ref-new", "auth-code"), CancellationToken.None);

        (await StreakAsync(TrueLayerFailureClassifier.ProviderName, nameof(BankAccount), account.Id))
            .Should().Be(EndedByTheReconnect);
    }

    [Fact]
    public async Task RenewingAConsentTheOwnerWasWarnedWouldExpire_KeepsTheStreak()
    {
        var (finalize, account, oldConnection) = await TrueLayerReconnectAsync();
        await WarnedOnTheThirdAsync(oldConnection.Id);

        await finalize.Handle(new FinalizeTrueLayerConnectCommand(_user, "ref-new", "auth-code"), CancellationToken.None);

        // 1..5 December counted; the 6th has no sync yet and is still open.
        (await StreakAsync(TrueLayerFailureClassifier.ProviderName, nameof(BankAccount), account.Id))
            .Should().Be(new SyncStreak(5, 5, null, null, Dec1));
    }

    [Fact]
    public async Task ReconsentingLongAfterTheWarnedConsentLapsed_KeepsTheStreak()
    {
        var (finalize, account, oldConnection) = await TrueLayerReconnectAsync(syncedThrough: 3);

        // The last expiry reminder: the reminder job stops once the consent has expired (4 December).
        await WarnedOnTheThirdAsync(oldConnection.Id);

        // The consent lapses on 4 December: refused at 08:00, and the attempt half an hour later confirms it.
        var subject = new ConnectionHealthSubject(
            TrueLayerFailureClassifier.ProviderName, nameof(BankAccount), account.Id, _user, ConnectionId: oldConnection.Id);
        var lapse = ProviderFailure.CredentialDefinitive("ITEM_LOGIN_REQUIRED");
        var health = new ConnectionHealth();
        var firstRefusal = new DateTimeOffset(2026, 12, 4, 8, 0, 0, TimeSpan.Zero);
        foreach (var refusedAt in new[] { firstRefusal, firstRefusal.AddMinutes(30) })
        {
            var evaluation = ConnectionHealthPolicy.RecordFailure(health, lapse, refusedAt, new ConnectionHealthOptions());
            await _recorder.RecordAsync(subject, evaluation, lapse, true, refusedAt);
            health = evaluation.Health;
        }

        // The owner renews the consent 16 days after it lapsed, past the warning window.
        _time.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        await finalize.Handle(new FinalizeTrueLayerConnectCommand(_user, "ref-new", "auth-code"), CancellationToken.None);

        // 1..3 December counted; held since the lapse, with no sync yet on the new consent.
        (await StreakAsync(TrueLayerFailureClassifier.ProviderName, nameof(BankAccount), account.Id))
            .Should().Be(new SyncStreak(3, 3, null, null, Dec1, AwaitingReconsent: true));
    }

    [Fact]
    public async Task IbkrFlexTokenReplacedOnAHealthyCredential_EndsItsStreak()
    {
        var credential = new IBKRFlexCredential(_user, "123456", [1], [2], [3], 1);
        await SyncedFromTheFirstAsync(IbkrFlexFailureClassifier.ProviderName, nameof(IBKRFlexCredential), credential.Id);
        var repository = new Mock<IIBKRFlexCredentialRepository>();
        repository.Setup(r => r.GetByUserIdAsync(_user, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        var jobs = new Mock<IBackgroundJobClient>();
        jobs.Setup(j => j.Create(It.IsAny<Job>(), It.IsAny<IState>())).Returns("1");
        var connector = new IbkrFlexConnector(
            repository.Object, StubEncryption(), Mock.Of<IIbkrFlexClient>(), jobs.Object, NullLogger<IbkrFlexConnector>.Instance,
            [_recorder], _time);

        await connector.ConnectAsync(_user, new ConnectIbkrFlexArtifacts("new-token", "123456"), CancellationToken.None);

        (await StreakAsync(IbkrFlexFailureClassifier.ProviderName, nameof(IBKRFlexCredential), credential.Id))
            .Should().Be(EndedByTheReconnect);
    }

    [Fact]
    public async Task IbkrOAuthDisconnectedAndConnectedAgain_EndsItsStreak()
    {
        var credential = new IBKRCredential(
            _user, "FINSENTRY", "access-token", "dh-pem", [1], [2], [3], [4], [5], [6], [7], [8], [9], keyVersion: 1);
        credential.Deactivate();
        await SyncedFromTheFirstAsync(IbkrFailureClassifier.ProviderName, nameof(IBKRCredential), credential.Id);
        var repository = new Mock<IIBKRCredentialRepository>();
        repository.Setup(r => r.GetByUserIdAsync(_user, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        var connector = new IBKRConnector(repository.Object, StubEncryption(), NullLogger<IBKRConnector>.Instance, [_recorder], _time);

        await connector.ConnectAsync(
            _user, new ConnectIBKRArtifacts("FINSENTRY", "access-token-2", "token-secret", "sig-pem", "enc-pem", "dh-pem"),
            CancellationToken.None);

        (await StreakAsync(IbkrFailureClassifier.ProviderName, nameof(IBKRCredential), credential.Id))
            .Should().Be(EndedByTheReconnect);
    }

    [Fact]
    public async Task CryptoVenueDisconnectedAndKeyedAgain_EndsItsStreak()
    {
        var credential = ExchangeCredential.Create(_user, CryptoExchangeProvider.Binance, [1], [2], [3], [4], [5], [6], 1);
        credential.Deactivate();
        await SyncedFromTheFirstAsync(CryptoExchangeProvider.Binance, nameof(ExchangeCredential), credential.Id);
        var repository = new Mock<IExchangeCredentialRepository>();
        repository.Setup(r => r.GetAsync(_user, CryptoExchangeProvider.Binance, It.IsAny<CancellationToken>()))
            .ReturnsAsync(credential);
        var binance = new Mock<ICryptoExchangeAdapter>();
        binance.SetupGet(a => a.ExchangeName).Returns(CryptoExchangeProvider.Binance);
        var sync = new Mock<ICommandHandler<SyncExchangeHoldingsCommand, SyncExchangeHoldingsResult>>();
        sync.Setup(h => h.Handle(It.IsAny<SyncExchangeHoldingsCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SyncExchangeHoldingsResult(0, ReconnectedAt.UtcDateTime));
        var handler = new ConnectExchangeCommandHandler(
            repository.Object, new CryptoExchangeAdapterRegistry([binance.Object]), StubEncryption(), sync.Object, [_recorder], _time);

        await handler.Handle(
            new ConnectExchangeCommand(_user, CryptoExchangeProvider.Binance, "new-key", "new-secret"), CancellationToken.None);

        (await StreakAsync(CryptoExchangeProvider.Binance, nameof(ExchangeCredential), credential.Id))
            .Should().Be(EndedByTheReconnect);
    }

    [Fact]
    public async Task InzhurSessionPastedAgainOnAWorkingConnection_EndsItsStreak()
    {
        var credential = new InzhurCredential(_user);
        credential.StartSession(new EncryptedSecret([1], [2], [3], 1), new DateTime(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc));
        await SyncedFromTheFirstAsync(InzhurHoldingsMapper.Provider, nameof(InzhurCredential), credential.Id);
        var repository = new Mock<IInzhurCredentialRepository>();
        repository.Setup(r => r.GetByUserIdAsync(_user, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        var api = new Mock<IInzhurApiClient>();
        api.Setup(a => a.RefreshAsync(It.IsAny<InzhurSession>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(InzhurFakes.Session());
        var connector = new InzhurConnector(
            repository.Object, Mock.Of<IBrokerageHoldingRepository>(), api.Object, Mock.Of<IInzhurSyncService>(),
            new FakeSessionGate(), new FakeEncryption(), Mock.Of<IAlertGeneratorService>(), Options.Create(new InzhurOptions()),
            _time, NullLogger<InzhurConnector>.Instance, [_recorder]);

        await connector.ConnectSessionAsync(_user, "fake-pasted-refresh", CancellationToken.None);

        (await StreakAsync(InzhurHoldingsMapper.Provider, nameof(InzhurCredential), credential.Id))
            .Should().Be(EndedByTheReconnect);
    }

    /// <summary>A TrueLayer account on its old consent, and the finalize of the new consent the owner granted.</summary>
    private async Task<(FinalizeTrueLayerConnectCommandHandler Finalize, BankAccount Account, TrueLayerConnection Old)>
        TrueLayerReconnectAsync(int syncedThrough = 5)
    {
        var oldConnection = new TrueLayerConnection(_user, "ob-aib", "AIB", "ref-old");
        var newConnection = new TrueLayerConnection(_user, "ob-aib", "AIB", "ref-new");
        var account = new BankAccount(_user, "tl-acc-aib", "AIB", "checking", "1234", "Owner", "EUR", _user, "truelayer")
        {
            TrueLayerConnectionId = oldConnection.Id,
        };
        await SyncedFromTheFirstAsync(TrueLayerFailureClassifier.ProviderName, nameof(BankAccount), account.Id, syncedThrough);

        var client = new Mock<ITrueLayerClient>();
        client.Setup(c => c.ExchangeCodeAsync("auth-code", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrueLayerTokenSet("access-token", "refresh-token", 3600));
        client.Setup(c => c.ListAccountsAsync("access-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new TrueLayerAccountInfo("tl-acc-aib", "Current", "EUR", "AIB", "checking", null, "1234")]);
        client.Setup(c => c.ListCardsAsync("access-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<TrueLayerAccountInfo>());
        var connections = new Mock<ITrueLayerConnectionRepository>();
        connections.Setup(c => c.GetByUserAndReferenceAsync(_user, "ref-new", It.IsAny<CancellationToken>())).ReturnsAsync(newConnection);
        connections.Setup(c => c.UpdateAsync(It.IsAny<TrueLayerConnection>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TrueLayerConnection c, CancellationToken _) => c);
        var accounts = new Mock<IBankAccountRepository>();
        accounts.Setup(a => a.GetByExternalAccountIdUnscopedAsync("tl-acc-aib", It.IsAny<CancellationToken>())).ReturnsAsync(account);
        accounts.Setup(a => a.UpdateAsync(It.IsAny<BankAccount>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((BankAccount a, CancellationToken _) => a);

        var finalize = new FinalizeTrueLayerConnectCommandHandler(
            client.Object, connections.Object, StubEncryption(), accounts.Object, Mock.Of<IScheduledSyncService>(),
            Mock.Of<IBankConnectionHealth>(), Options.Create(new TrueLayerOptions()),
            NullLogger<FinalizeTrueLayerConnectCommandHandler>.Instance, [_recorder], _time);
        return (finalize, account, oldConnection);
    }

    private async Task WarnedOnTheThirdAsync(Guid connectionId)
    {
        await using var scope = _sp.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AlertsDbContext>();
        db.Alerts.Add(new Alert
        {
            UserId = _user,
            Type = AlertType.ConsentExpiring,
            ReferenceId = connectionId,
            CreatedAt = new DateTimeOffset(2026, 12, 3, 7, 0, 0, TimeSpan.Zero),
        });
        await db.SaveChangesAsync();
    }

    private static ICredentialEncryptionService StubEncryption()
    {
        var encryption = new Mock<ICredentialEncryptionService>();
        encryption.Setup(e => e.Encrypt(It.IsAny<string>())).Returns(new EncryptionResult([1], [2], [3], 1));
        return encryption.Object;
    }

    private async Task SyncedFromTheFirstAsync(string provider, string kind, Guid subjectId, int throughDay = 5)
    {
        await using var scope = _sp.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AlertsDbContext>();
        for (var day = 1; day <= throughDay; day++)
        {
            db.SyncDays.Add(new SyncDayRecord
            {
                UserId = _user,
                Provider = provider,
                Kind = kind,
                SubjectId = subjectId,
                Day = new DateOnly(2026, 12, day),
                Succeeded = true,
            });
        }

        await db.SaveChangesAsync();
    }

    private async Task<SyncStreak> StreakAsync(string provider, string kind, Guid subjectId)
    {
        await using var scope = _sp.CreateAsyncScope();
        var read = await new SyncStreakReader(scope.ServiceProvider.GetRequiredService<AlertsDbContext>()).GetAsync(
            _user, [new ConnectionHealthEntry(provider, kind, subjectId, new ConnectionHealth())],
            DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime));
        return read.Single().Streak;
    }
}
