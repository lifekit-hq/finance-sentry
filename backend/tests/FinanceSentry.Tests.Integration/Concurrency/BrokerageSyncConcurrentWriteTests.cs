namespace FinanceSentry.Tests.Integration.Concurrency;

using FinanceSentry.Core.Auth;
using FinanceSentry.Modules.BrokerageSync.Application.Services;
using FinanceSentry.Modules.BrokerageSync.Domain;
using FinanceSentry.Modules.BrokerageSync.Infrastructure.IBKR.Flex;
using FinanceSentry.Modules.BrokerageSync.Infrastructure.Persistence;
using FinanceSentry.Modules.BrokerageSync.Infrastructure.Persistence.Repositories;
using FinanceSentry.Tests.Integration.Shared;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Infrastructure.Encryption;
using FinanceSentry.Modules.BrokerageSync.Application.Commands;
using FinanceSentry.Modules.BrokerageSync.Application.Connect;
using FinanceSentry.Modules.BrokerageSync.Domain.Interfaces;
using FinanceSentry.Modules.BrokerageSync.Infrastructure.Inzhur;
using Microsoft.Extensions.Options;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

/// <summary>
/// Issue #1629: two overlapping Flex pulls for one person, and a sync that read a credential before a disconnect.
/// Each test lands the second writer between the first writer's read and its write. Real Postgres: the guards are
/// unique indexes and column-level writes.
/// </summary>
[Trait("Category", "Integration")]
public sealed class BrokerageSyncConcurrentWriteTests : IAsyncLifetime
{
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

    private BrokerageSyncDbContext CreateContext(PauseAfterFirstCommand? pause = null, Guid? user = null)
    {
        var options = new DbContextOptionsBuilder<BrokerageSyncDbContext>().UseNpgsql(_database!.ConnectionString);
        if (pause is not null)
            options.AddInterceptors(pause);
        return new BrokerageSyncDbContext(options.Options, new FixedCurrentUser(user));
    }

    [DockerRequiredFact]
    public async Task A_sync_that_read_a_flex_credential_does_not_undo_a_disconnect_that_landed_after_it()
    {
        var credential = new IBKRFlexCredential(_user, "query", [1], [2], [3], 1);
        await using (var seed = CreateContext())
        {
            seed.IBKRFlexCredentials.Add(credential);
            await seed.SaveChangesAsync();
        }

        await using var syncContext = CreateContext();
        var syncRepository = new IBKRFlexCredentialRepository(syncContext);
        var read = (await syncRepository.GetByUserIdUnscopedAsync(_user))!;

        await using (var disconnectContext = CreateContext())
        {
            var disconnectRepository = new IBKRFlexCredentialRepository(disconnectContext);
            var other = (await disconnectRepository.GetByUserIdUnscopedAsync(_user))!;
            other.Deactivate();
            disconnectRepository.Update(other);
            await disconnectRepository.SaveChangesAsync();
        }

        read.RecordUseSuccess();
        syncRepository.Update(read);
        await syncRepository.SaveChangesAsync();

        await using var verify = CreateContext();
        var stored = (await new IBKRFlexCredentialRepository(verify).GetByUserIdUnscopedAsync(_user))!;
        stored.IsActive.Should().BeFalse("the sync only wrote the columns it changed");
        stored.LastUsedAt.Should().NotBeNull();
    }

    [DockerRequiredFact]
    public async Task Two_flex_pulls_that_both_found_nothing_stored_leave_one_instrument_trade_and_cash_row()
    {
        var statement = new FlexStatementXml
        {
            AccountId = "U0000001",
            Trades = [Trade("0000abcd.00000001.01")],
            CashTransactions = [new FlexCashTransactionXml { Conid = "900000001", Isin = "US0000000001" }],
        };
        var fetcher = new Mock<IIbkrFlexStatementFetcher>();
        fetcher.Setup(f => f.FetchAsync(_user, It.IsAny<FlexStatementWindow?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(statement);

        var firstPause = new PauseAfterFirstCommand();
        var secondPause = new PauseAfterFirstCommand();
        await using var firstContext = CreateContext(firstPause);
        await using var secondContext = CreateContext(secondPause);

        var pullOne = Task.Run(() => ServiceOver(firstContext, fetcher.Object).SyncAsync(_user));
        var pullTwo = Task.Run(() => ServiceOver(secondContext, fetcher.Object).SyncAsync(_user));

        await Task.WhenAll(firstPause.Reached, secondPause.Reached);
        firstPause.Release();
        secondPause.Release();
        await Task.WhenAll(pullOne, pullTwo);

        await using var verify = CreateContext();
        (await verify.BrokerageInstruments.IgnoreQueryFilters([OwnerQueryFilter.Name]).CountAsync()).Should().Be(1);
        (await verify.BrokerageTrades.IgnoreQueryFilters([OwnerQueryFilter.Name]).CountAsync()).Should().Be(1);
        (await verify.BrokerageCashTransactions.IgnoreQueryFilters([OwnerQueryFilter.Name]).CountAsync()).Should().Be(1);
    }

    [DockerRequiredFact]
    public async Task Two_flex_pulls_that_both_found_no_trade_stored_leave_one_trade_row()
    {
        // The instrument is already stored, so the only race left is the one on the trade row.
        await PullAsync(new FlexStatementXml { AccountId = "U0000001", Trades = [Trade("0000abcd.00000002.01")] });

        await TwoPullsPausedOnAsync(
            "BrokerageTrades",
            new FlexStatementXml { AccountId = "U0000001", Trades = [Trade("0000abcd.00000001.01")] });

        await using var verify = CreateContext();
        (await verify.BrokerageTrades.IgnoreQueryFilters([OwnerQueryFilter.Name]).CountAsync(t => t.IbExecutionId == "0000abcd.00000001.01"))
            .Should().Be(1);
    }

    [DockerRequiredFact]
    public async Task Two_flex_pulls_that_both_found_no_cash_row_stored_leave_one_cash_row()
    {
        // The instrument and trade are already stored, so the only race left is the one on the cash row.
        var statement = new FlexStatementXml
        {
            AccountId = "U0000001",
            Trades = [Trade("0000abcd.00000001.01")],
            CashTransactions = [new FlexCashTransactionXml { Conid = "900000001", Isin = "US0000000001" }],
        };
        await PullAsync(new FlexStatementXml { AccountId = "U0000001", Trades = [Trade("0000abcd.00000001.01")] });

        await TwoPullsPausedOnAsync("BrokerageCashTransactions", statement);

        await using var verify = CreateContext();
        (await verify.BrokerageCashTransactions.IgnoreQueryFilters([OwnerQueryFilter.Name]).CountAsync()).Should().Be(1);
    }

    private async Task PullAsync(FlexStatementXml statement)
    {
        var fetcher = new Mock<IIbkrFlexStatementFetcher>();
        fetcher.Setup(f => f.FetchAsync(_user, It.IsAny<FlexStatementWindow?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(statement);
        await using var context = CreateContext();
        await ServiceOver(context, fetcher.Object).SyncAsync(_user);
    }

    private async Task TwoPullsPausedOnAsync(string table, FlexStatementXml statement)
    {
        var fetcher = new Mock<IIbkrFlexStatementFetcher>();
        fetcher.Setup(f => f.FetchAsync(_user, It.IsAny<FlexStatementWindow?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(statement);

        var firstPause = new PauseAfterFirstCommand(table);
        var secondPause = new PauseAfterFirstCommand(table);
        await using var firstContext = CreateContext(firstPause);
        await using var secondContext = CreateContext(secondPause);

        var pullOne = Task.Run(() => ServiceOver(firstContext, fetcher.Object).SyncAsync(_user));
        var pullTwo = Task.Run(() => ServiceOver(secondContext, fetcher.Object).SyncAsync(_user));

        await Task.WhenAll(firstPause.Reached, secondPause.Reached);
        firstPause.Release();
        secondPause.Release();
        await Task.WhenAll(pullOne, pullTwo);
    }

    private static IbkrFlexTradeSyncService ServiceOver(BrokerageSyncDbContext context, IIbkrFlexStatementFetcher fetcher) =>
        new(fetcher, new BrokerageInstrumentRepository(context), new BrokerageTradeRepository(context),
            new BrokerageCashTransactionRepository(context), Mock.Of<IIbkrFlexHoldingsSyncService>(),
            NullLogger<IbkrFlexTradeSyncService>.Instance);

    private static FlexTradeXml Trade(string execId) => new()
    {
        AccountId = "U0000001",
        Currency = "USD",
        FxRateToBase = "1",
        AssetCategory = "STK",
        Symbol = "ZZZQ",
        Conid = "900000001",
        Isin = "US0000000001",
        TradeId = "700000001",
        TradeDate = "20220103",
        TradeTime = "143000",
        Quantity = "10",
        TradePrice = "123.45",
        Proceeds = "-1234.50",
        Taxes = "0",
        IbCommission = "-1.00",
        IbCommissionCurrency = "USD",
        OpenCloseIndicator = "O",
        CostBasis = "1235.50",
        RealizedPnl = "0",
        IbExecutionId = execId,
        OpenDateTime = "20220103;143000",
    };
    [DockerRequiredFact]
    public async Task A_disconnect_that_lands_while_ibkr_is_being_read_is_not_undone_by_the_sync()
    {
        await ConnectIbkrAsync();

        await SyncIbkrAsync(async () =>
        {
            await using var context = CreateContext(user: _user);
            await new DisconnectIBKRCommandHandler(
                    new IBKRCredentialRepository(context), new BrokerageHoldingRepository(context))
                .Handle(new DisconnectIBKRCommand(_user), CancellationToken.None);
        }, Position("MSFT"));

        await using var verify = CreateContext();
        (await verify.BrokerageHoldings.IgnoreQueryFilters([OwnerQueryFilter.Name]).CountAsync()).Should().Be(0);
    }

    [DockerRequiredFact]
    public async Task An_ibkr_sync_does_not_remove_a_position_a_sync_that_read_the_broker_later_stored()
    {
        await ConnectIbkrAsync();

        await SyncIbkrAsync(() => StoreHoldingAsync("NVDA"), Position("MSFT"));

        (await StoredSymbolsAsync()).Should().BeEquivalentTo(["MSFT", "NVDA"]);
    }

    [DockerRequiredFact]
    public async Task A_flex_apply_does_not_remove_a_position_stored_after_it_started()
    {
        var pause = new PauseAfterFirstCommand();
        await using var context = CreateContext(pause);
        var apply = Task.Run(() => FlexHoldings(context).ApplyAsync(_user, FlexStatement("MSFT")));

        await pause.Reached;
        await StoreHoldingAsync("NVDA");
        pause.Release();
        await apply;

        (await StoredSymbolsAsync()).Should().BeEquivalentTo(["MSFT", "NVDA"]);
    }

    [DockerRequiredFact]
    public async Task A_flex_apply_does_not_remove_a_position_stored_after_its_statement_was_requested()
    {
        var requestedAt = DateTime.UtcNow;
        await StoreHoldingAsync("NVDA");

        await using var context = CreateContext();
        await FlexHoldings(context).ApplyAsync(_user, FlexStatement("MSFT"), readAt: requestedAt);

        (await StoredSymbolsAsync()).Should().BeEquivalentTo(["MSFT", "NVDA"]);
    }

    [DockerRequiredFact]
    public async Task Two_flex_applies_that_both_found_no_instrument_store_one()
    {
        var firstPause = new PauseAfterFirstCommand("BrokerageInstruments");
        var secondPause = new PauseAfterFirstCommand("BrokerageInstruments");
        await using var firstContext = CreateContext(firstPause);
        await using var secondContext = CreateContext(secondPause);

        var applyOne = Task.Run(() => FlexHoldings(firstContext).ApplyAsync(_user, FlexStatement("MSFT")));
        var applyTwo = Task.Run(() => FlexHoldings(secondContext).ApplyAsync(_user, FlexStatement("MSFT")));

        await Task.WhenAll(firstPause.Reached, secondPause.Reached);
        firstPause.Release();
        secondPause.Release();
        await Task.WhenAll(applyOne, applyTwo);

        await using var verify = CreateContext();
        (await verify.BrokerageInstruments.IgnoreQueryFilters([OwnerQueryFilter.Name]).CountAsync()).Should().Be(1);
    }

    [DockerRequiredFact]
    public async Task Two_ibkr_syncs_that_both_found_no_instrument_store_one()
    {
        await ConnectIbkrAsync();
        var firstPause = new PauseAfterFirstCommand("BrokerageInstruments");
        var secondPause = new PauseAfterFirstCommand("BrokerageInstruments");

        var syncOne = Task.Run(() => SyncIbkrAsync(() => Task.CompletedTask, Position("MSFT"), firstPause));
        var syncTwo = Task.Run(() => SyncIbkrAsync(() => Task.CompletedTask, Position("MSFT"), secondPause));

        await Task.WhenAll(firstPause.Reached, secondPause.Reached);
        firstPause.Release();
        secondPause.Release();
        await Task.WhenAll(syncOne, syncTwo);

        await using var verify = CreateContext();
        (await verify.BrokerageInstruments.IgnoreQueryFilters([OwnerQueryFilter.Name]).CountAsync()).Should().Be(1);
    }

    [DockerRequiredFact]
    public async Task A_classification_set_while_a_sync_holds_the_instrument_survives_the_syncs_write()
    {
        var instrument = new BrokerageInstrument(_user, "ibkr", 265598, "MSFT", "STK", null);
        await using (var seed = CreateContext())
        {
            seed.BrokerageInstruments.Add(instrument);
            await seed.SaveChangesAsync();
        }

        await using var syncContext = CreateContext();
        var sync = new BrokerageInstrumentRepository(syncContext);
        var read = (await sync.GetByConidUnscopedAsync(_user, "ibkr", 265598))!;

        await using (var userContext = CreateContext(user: _user))
        {
            await new SetInstrumentClassificationCommandHandler(new BrokerageInstrumentRepository(userContext))
                .Handle(new SetInstrumentClassificationCommand(_user, instrument.Id, InstrumentClassification.OffshoreFund), CancellationToken.None);
        }

        read.RefreshIdentity(read.Symbol, read.InstrumentType, read.Isin, "NASDAQ");
        sync.Update(read);
        await sync.SaveChangesAsync();

        await using var verify = CreateContext();
        var stored = await verify.BrokerageInstruments.IgnoreQueryFilters([OwnerQueryFilter.Name]).AsNoTracking().SingleAsync();
        stored.Classification.Should().Be(InstrumentClassification.OffshoreFund);
        stored.ListingExchange.Should().Be("NASDAQ");
    }

    [DockerRequiredFact]
    public async Task A_sync_result_written_back_does_not_reactivate_a_disconnected_ibkr_connection()
    {
        await ConnectIbkrAsync();
        await using var syncContext = CreateContext();
        var sync = new IBKRCredentialRepository(syncContext);
        var read = (await sync.GetByUserIdUnscopedAsync(_user))!;

        await using (var otherContext = CreateContext())
        {
            var other = new IBKRCredentialRepository(otherContext);
            var credential = (await other.GetByUserIdUnscopedAsync(_user))!;
            credential.Deactivate();
            other.Update(credential);
            await other.SaveChangesAsync();
        }

        read.RecordSyncSuccess();
        sync.Update(read);
        await sync.SaveChangesAsync();

        await using var verify = CreateContext();
        (await new IBKRCredentialRepository(verify).GetByUserIdUnscopedAsync(_user))!.IsActive.Should().BeFalse();
    }

    [DockerRequiredFact]
    public async Task An_inzhur_disconnect_waits_for_a_read_in_flight_and_removes_what_it_stored()
    {
        await using (var seed = CreateContext())
        {
            seed.InzhurCredentials.Add(new InzhurCredential(_user));
            await seed.SaveChangesAsync();
        }

        var gate = new TurnGate();
        var reading = await gate.EnterAsync(_user);

        await using var disconnectContext = CreateContext(user: _user);
        var connector = new InzhurConnector(
            new InzhurCredentialRepository(disconnectContext),
            new BrokerageHoldingRepository(disconnectContext),
            Mock.Of<IInzhurApiClient>(),
            Mock.Of<IInzhurSyncService>(),
            gate,
            Mock.Of<ICredentialEncryptionService>(),
            Mock.Of<IAlertGeneratorService>(),
            Options.Create(new InzhurOptions()),
            TimeProvider.System,
            NullLogger<InzhurConnector>.Instance);
        var disconnect = Task.Run(() => connector.DisconnectAsync(_user, CancellationToken.None));
        await Task.WhenAny(disconnect, gate.Queued);

        await StoreHoldingAsync("FUND", "inzhur");
        reading.Dispose();
        await disconnect;

        (await StoredSymbolsAsync()).Should().BeEmpty();
    }

    private async Task ConnectIbkrAsync()
    {
        var credential = new IBKRCredential(
            _user, "consumer", "token", "dh", [1], [2], [3], [4], [5], [6], [7], [8], [9], 1);
        credential.UpdateAccountId("account");
        await using var seed = CreateContext();
        seed.IBKRCredentials.Add(credential);
        await seed.SaveChangesAsync();
    }

    private static BrokerPosition Position(string symbol) => new(symbol, "STK", 10m, 1_000m, Conid: 265598);

    /// <summary>One live sync in which <paramref name="whileReading"/> runs between the broker call and its answer.</summary>
    private async Task SyncIbkrAsync(Func<Task> whileReading, BrokerPosition position, PauseAfterFirstCommand? pause = null)
    {
        var adapter = new Mock<IBrokerAdapter>();
        adapter.Setup(a => a.GetPositionsAsync(It.IsAny<Guid>(), "account", It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                await whileReading();
                return [position];
            });
        await using var context = CreateContext(pause);
        await new SyncIBKRHoldingsCommandHandler(
                new IBKRCredentialRepository(context),
                new BrokerageHoldingRepository(context),
                new BrokerageInstrumentRepository(context),
                adapter.Object)
            .Handle(new SyncIBKRHoldingsCommand(_user), CancellationToken.None);
    }

    private static IbkrFlexHoldingsSyncService FlexHoldings(BrokerageSyncDbContext context) => new(
        new IBKRCredentialRepository(context),
        new BrokerageHoldingRepository(context),
        new BrokerageInstrumentRepository(context),
        NullLogger<IbkrFlexHoldingsSyncService>.Instance);

    private static FlexStatementXml FlexStatement(string symbol) => new()
    {
        ToDate = DateTime.UtcNow.ToString("yyyyMMdd"),
        OpenPositions =
        [
            new FlexOpenPositionXml
            {
                Symbol = symbol, AssetCategory = "STK", Currency = "USD", Conid = "265598",
                Position = "10", PositionValue = "1000", LevelOfDetail = "SUMMARY",
            },
        ],
    };

    private async Task StoreHoldingAsync(string symbol, string provider = "ibkr")
    {
        await using var context = CreateContext();
        await new BrokerageHoldingRepository(context)
            .UpsertRangeAsync([new BrokerageHolding(_user, symbol, "STK", 1m, 100m, provider)]);
    }

    private async Task<List<string>> StoredSymbolsAsync()
    {
        await using var verify = CreateContext();
        return await verify.BrokerageHoldings.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Select(h => h.Symbol)
            .ToListAsync();
    }

    /// <summary>A one-turn gate that says when a second caller has had to queue for it.</summary>
    private sealed class TurnGate : IInzhurSessionGate
    {
        private readonly SemaphoreSlim _turn = new(1, 1);
        private readonly TaskCompletionSource _queued = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Queued => _queued.Task;

        public async Task<IDisposable> EnterAsync(Guid userId, CancellationToken ct = default)
        {
            var wait = _turn.WaitAsync(ct);
            if (!wait.IsCompleted)
                _queued.TrySetResult();
            await wait;
            return new Turn(_turn);
        }

        private sealed class Turn(SemaphoreSlim turn) : IDisposable
        {
            public void Dispose() => turn.Release();
        }
    }
}
