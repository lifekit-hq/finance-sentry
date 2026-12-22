namespace FinanceSentry.Tests.Integration.Concurrency;

using FinanceSentry.Core.Auth;
using FinanceSentry.Modules.CryptoSync.Domain;
using FinanceSentry.Modules.CryptoSync.Domain.Interfaces;
using FinanceSentry.Modules.CryptoSync.Infrastructure.Persistence;
using FinanceSentry.Modules.CryptoSync.Infrastructure.Persistence.Repositories;
using FinanceSentry.Tests.Integration.Shared;
using FinanceSentry.Infrastructure.Encryption;
using FinanceSentry.Modules.CryptoSync.Application.Commands;
using FinanceSentry.Modules.CryptoSync.Application.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

/// <summary>
/// Issue #1629: two overlapping syncs, or a sync and a disconnect, of one venue. Each test lands the second writer
/// between the first writer's read and its write. Real Postgres: the guards are WHERE clauses and unique indexes.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CryptoSyncConcurrentWriteTests : IAsyncLifetime
{
    private const string Provider = CryptoExchangeProvider.Binance;

    private readonly Guid _user = Guid.NewGuid();
    private TestDatabase? _database;

    public async Task InitializeAsync()
    {
        _database = await PostgresServer.Postgres16.CreateDatabaseAsync();
        await using var setup = CreateContext();
        await setup.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    private CryptoSyncDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<CryptoSyncDbContext>().UseNpgsql(_database!.ConnectionString).Options,
            new FixedCurrentUser(null));

    private static CryptoTrade Trade(string id) => new(
        TradeId: id, Asset: "BTC", QuoteAsset: "USDT", Quantity: 1m, PriceUsd: 50_000m, QuoteQuantityUsd: 50_000m,
        IsBuyer: true, Fee: null, FeeAsset: null, FeeUsd: null, Timestamp: DateTime.UtcNow.AddMinutes(-5));

    [DockerRequiredFact]
    public async Task A_sync_that_read_a_credential_does_not_undo_a_disconnect_that_landed_after_it()
    {
        var credential = ExchangeCredential.Create(_user, Provider, [1], [2], [3], [4], [5], [6], 1);
        await using (var seed = CreateContext())
        {
            seed.ExchangeCredentials.Add(credential);
            await seed.SaveChangesAsync();
        }

        await using var syncContext = CreateContext();
        var syncRepository = new ExchangeCredentialRepository(syncContext);
        var read = (await syncRepository.GetUnscopedAsync(_user, Provider))!;

        await using (var disconnectContext = CreateContext())
        {
            var disconnectRepository = new ExchangeCredentialRepository(disconnectContext);
            var other = (await disconnectRepository.GetUnscopedAsync(_user, Provider))!;
            other.Deactivate();
            disconnectRepository.Update(other);
            await disconnectRepository.SaveChangesAsync();
        }

        read.MarkSynced(DateTime.UtcNow);
        syncRepository.Update(read);
        await syncRepository.SaveChangesAsync();

        await using var verify = CreateContext();
        var stored = (await new ExchangeCredentialRepository(verify).GetUnscopedAsync(_user, Provider))!;
        stored.IsActive.Should().BeFalse("the sync only wrote the columns it changed");
        stored.LastSyncAt.Should().NotBeNull();
    }

    [DockerRequiredFact]
    public async Task A_sync_that_no_longer_sees_an_asset_does_not_close_it_after_a_newer_sync_saw_it()
    {
        var olderRead = CryptoHolding.Create(_user, Provider, "ETH", 1m, 0m, 100m);
        await using (var seed = CreateContext())
        {
            await new CryptoHoldingRepository(seed).UpsertRangeAsync([olderRead]);
        }

        var newerRead = CryptoHolding.Create(_user, Provider, "ETH", 2m, 0m, 250m);
        await using (var newer = CreateContext())
        {
            await new CryptoHoldingRepository(newer).UpsertRangeAsync([newerRead]);
        }

        await using var older = CreateContext();
        var closed = await new CryptoHoldingRepository(older).CloseMissingUnscopedAsync(
            _user, Provider, freshAssets: [], notRefreshedAfter: olderRead.SyncedAt);

        closed.Should().BeEmpty();
        await using var verify = CreateContext();
        var row = await verify.CryptoHoldings.IgnoreQueryFilters([OwnerQueryFilter.Name]).AsNoTracking().SingleAsync();
        row.ClosedAt.Should().BeNull();
        row.FreeQuantity.Should().Be(2m);
    }

    [DockerRequiredFact]
    public async Task A_sync_closes_an_asset_it_no_longer_sees_when_nothing_newer_touched_it()
    {
        var held = CryptoHolding.Create(_user, Provider, "ETH", 1m, 0m, 100m);
        await using (var seed = CreateContext())
        {
            await new CryptoHoldingRepository(seed).UpsertRangeAsync([held]);
        }

        await using var sync = CreateContext();
        var closed = await new CryptoHoldingRepository(sync).CloseMissingUnscopedAsync(
            _user, Provider, freshAssets: [], notRefreshedAfter: DateTime.UtcNow);

        closed.Should().BeEquivalentTo(["ETH"]);
        await using var verify = CreateContext();
        (await verify.CryptoHoldings.IgnoreQueryFilters([OwnerQueryFilter.Name]).AsNoTracking().SingleAsync())
            .ClosedAt.Should().NotBeNull();
    }

    [DockerRequiredFact]
    public async Task Two_walks_that_both_found_a_fill_new_record_it_once_and_both_save()
    {
        var firstPause = new PauseAfterFirstCommand();
        var secondPause = new PauseAfterFirstCommand();
        await using var pausedFirst = PausedContext(firstPause);
        await using var pausedSecond = PausedContext(secondPause);

        var walkOne = Task.Run(async () =>
        {
            await new CryptoTradeRepository(pausedFirst).AddNewAsync(_user, Provider, [Trade("t-1")]);
            await pausedFirst.SaveChangesAsync();
        });
        var walkTwo = Task.Run(async () =>
        {
            await new CryptoTradeRepository(pausedSecond).AddNewAsync(_user, Provider, [Trade("t-1")]);
            await pausedSecond.SaveChangesAsync();
        });

        await Task.WhenAll(firstPause.Reached, secondPause.Reached);
        firstPause.Release();
        secondPause.Release();
        await Task.WhenAll(walkOne, walkTwo);

        await using var verify = CreateContext();
        (await verify.CryptoTrades.IgnoreQueryFilters([OwnerQueryFilter.Name]).CountAsync()).Should().Be(1);
    }

    [DockerRequiredFact]
    public async Task Two_walks_that_both_found_a_movement_new_record_it_once_and_both_save()
    {
        var flow = new CryptoFlow(
            EventId: "f-1", ProviderType: CryptoFlowTypes.FiatDeposit, OccurredAt: DateTime.UtcNow.AddHours(-1), Amount: 100m,
            Unit: "EUR", IsFiat: true, UnitPriceUsd: null, Fee: null, FeeUnit: null, CounterpartyRef: null,
            Status: "completed", TxRef: null, Network: null);
        var firstPause = new PauseAfterFirstCommand();
        var secondPause = new PauseAfterFirstCommand();
        await using var pausedFirst = PausedContext(firstPause);
        await using var pausedSecond = PausedContext(secondPause);

        var walkOne = Task.Run(async () =>
        {
            await new CryptoFlowEventRepository(pausedFirst).AddNewUnscopedAsync(_user, Provider, [flow], DateTime.UtcNow);
            await pausedFirst.SaveChangesAsync();
        });
        var walkTwo = Task.Run(async () =>
        {
            await new CryptoFlowEventRepository(pausedSecond).AddNewUnscopedAsync(_user, Provider, [flow], DateTime.UtcNow);
            await pausedSecond.SaveChangesAsync();
        });

        await Task.WhenAll(firstPause.Reached, secondPause.Reached);
        firstPause.Release();
        secondPause.Release();
        await Task.WhenAll(walkOne, walkTwo);

        await using var verify = CreateContext();
        (await verify.CryptoFlowEvents.IgnoreQueryFilters([OwnerQueryFilter.Name]).CountAsync()).Should().Be(1);
    }

    private CryptoSyncDbContext PausedContext(PauseAfterFirstCommand pause) =>
        new(new DbContextOptionsBuilder<CryptoSyncDbContext>().UseNpgsql(_database!.ConnectionString)
                .AddInterceptors(pause).Options,
            new FixedCurrentUser(null));
    [DockerRequiredFact]
    public async Task A_disconnect_that_lands_while_the_venue_is_being_read_is_not_undone_by_the_sync()
    {
        await ConnectAsync();
        var adapter = new Mock<ICryptoExchangeAdapter>();
        adapter.SetupGet(a => a.ExchangeName).Returns(Provider);
        adapter.Setup(a => a.GetHoldingsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                await DisconnectAsync();
                return [new CryptoAssetBalance("ETH", 1m, 0m, 100m, false)];
            });

        await using var syncContext = CreateContext();
        await new SyncExchangeHoldingsCommandHandler(
                new ExchangeCredentialRepository(syncContext),
                new CryptoHoldingRepository(syncContext),
                new CryptoTradeRepository(syncContext),
                new CryptoFlowEventRepository(syncContext),
                new CryptoExchangeAdapterRegistry([adapter.Object]),
                Mock.Of<ICredentialEncryptionService>(e =>
                    e.Decrypt(It.IsAny<byte[]>(), It.IsAny<byte[]>(), It.IsAny<byte[]>(), It.IsAny<int>()) == "key"),
                new CostBasisCalculator(),
                new ForwardCostBasisLedger(),
                TimeProvider.System,
                NullLogger<SyncExchangeHoldingsCommandHandler>.Instance)
            .Handle(new SyncExchangeHoldingsCommand(_user, Provider), CancellationToken.None);

        await using var verify = CreateContext();
        (await verify.CryptoHoldings.IgnoreQueryFilters([OwnerQueryFilter.Name]).CountAsync()).Should().Be(0);
    }

    [DockerRequiredFact]
    public async Task A_disconnect_that_arrives_while_holdings_are_being_stored_removes_them_too()
    {
        await ConnectAsync();
        Task disconnect = Task.CompletedTask;

        await using (var syncContext = CreateContext())
        {
            var holdings = new CryptoHoldingRepository(syncContext);
            await new ExchangeCredentialRepository(syncContext).WriteWhileConnectedUnscopedAsync(_user, Provider, async () =>
            {
                disconnect = Task.Run(DisconnectAsync);
                await LockWait.UntilBlockedOrDoneAsync(_database!.ConnectionString, disconnect);
                await holdings.UpsertRangeAsync([CryptoHolding.Create(_user, Provider, "ETH", 1m, 0m, 100m)]);
            });
        }

        await disconnect;

        await using var verify = CreateContext();
        (await verify.CryptoHoldings.IgnoreQueryFilters([OwnerQueryFilter.Name]).CountAsync()).Should().Be(0);
    }

    private async Task ConnectAsync()
    {
        await using var seed = CreateContext();
        seed.ExchangeCredentials.Add(ExchangeCredential.Create(_user, Provider, [1], [2], [3], [4], [5], [6], 1));
        await seed.SaveChangesAsync();
    }

    private async Task DisconnectAsync()
    {
        await using var context = new CryptoSyncDbContext(
            new DbContextOptionsBuilder<CryptoSyncDbContext>().UseNpgsql(_database!.ConnectionString).Options,
            new FixedCurrentUser(_user));
        await new DisconnectExchangeCommandHandler(
                new ExchangeCredentialRepository(context), new CryptoHoldingRepository(context))
            .Handle(new DisconnectExchangeCommand(_user, Provider), CancellationToken.None);
    }
}
