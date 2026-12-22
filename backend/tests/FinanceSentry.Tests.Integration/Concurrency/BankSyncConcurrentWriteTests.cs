namespace FinanceSentry.Tests.Integration.Concurrency;

using FinanceSentry.Core.Auth;
using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Modules.BankSync.Infrastructure.Persistence;
using FinanceSentry.Modules.BankSync.Infrastructure.Persistence.Repositories;
using FinanceSentry.Tests.Integration.Shared;
using FinanceSentry.Core.Auditing;
using FinanceSentry.Core.Connections;
using FinanceSentry.Modules.BankSync.Application.Commands;
using FinanceSentry.Modules.BankSync.Application.Services.CategoryMapping;
using FinanceSentry.Modules.BankSync.Infrastructure.Jobs;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

/// <summary>
/// Issue #1629: an account written back after a sync claimed it, two saves of one person's payday settings and two
/// unpins of one merchant. Each test lands the second writer between the first writer's read and its write. Real
/// Postgres: the guards are column-level writes, a unique index and a DELETE that matches nothing.
/// </summary>
[Trait("Category", "Integration")]
public sealed class BankSyncConcurrentWriteTests : IAsyncLifetime
{
    private readonly Guid _user = Guid.NewGuid();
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

    private BankSyncDbContext CreateContext(Guid? actingUser, PauseAfterFirstCommand? pause = null)
    {
        var options = new DbContextOptionsBuilder<BankSyncDbContext>().UseNpgsql(_database!.ConnectionString);
        if (pause is not null)
            options.AddInterceptors(pause);
        return new BankSyncDbContext(options.Options, new FixedCurrentUser(actingUser));
    }

    [DockerRequiredFact]
    public async Task An_account_written_back_after_a_sync_claimed_it_stays_claimed()
    {
        var credential = new MonobankCredential(_user, [1], [2], [3], 1);
        var account = new BankAccount(
            _user, $"ext-{Guid.NewGuid():N}", "Bank", "checking", "1234", "Owner", "UAH", _user, "monobank")
        {
            MonobankCredentialId = credential.Id,
        };
        await using (var seed = CreateContext(null))
        {
            seed.AddRange(credential, account);
            await seed.SaveChangesAsync();
        }

        await using var writerContext = CreateContext(null);
        var writer = new BankAccountRepository(writerContext);
        var read = (await writer.GetByIdUnscopedAsync(account.Id))!;

        await using (var claimContext = CreateContext(null))
        {
            (await new BankAccountRepository(claimContext).TryClaimSyncUnscopedAsync(account.Id)).Should().BeTrue();
        }

        read.CurrentBalance = 123.45m;
        await writer.UpdateAsync(read);

        await using var verify = CreateContext(null);
        var stored = (await new BankAccountRepository(verify).GetByIdUnscopedAsync(account.Id))!;
        stored.SyncStatus.Should().Be("syncing", "the write-back changed only the balance");
        stored.CurrentBalance.Should().Be(123.45m);
    }

    [DockerRequiredFact]
    public async Task Two_first_saves_of_payday_settings_leave_one_row_holding_the_later_write()
    {
        var firstPause = new PauseAfterFirstCommand();
        var secondPause = new PauseAfterFirstCommand();
        await using var firstContext = CreateContext(_user, firstPause);
        await using var secondContext = CreateContext(_user, secondPause);

        var saveOne = Task.Run(() => new PaydayTransferSettingsRepository(firstContext).UpsertAsync(_user, 20_000m, 50m));
        var saveTwo = Task.Run(() => new PaydayTransferSettingsRepository(secondContext).UpsertAsync(_user, 25_000m, 100m));

        await Task.WhenAll(firstPause.Reached, secondPause.Reached);
        firstPause.Release();
        secondPause.Release();
        await Task.WhenAll(saveOne, saveTwo);

        await using var verify = CreateContext(null);
        var rows = await verify.PaydayTransferSettings.IgnoreQueryFilters([OwnerQueryFilter.Name]).AsNoTracking()
            .Where(s => s.UserId == _user)
            .ToListAsync();
        rows.Should().ContainSingle();
        rows[0].FixedOutflowUah.Should().BeOneOf(20_000m, 25_000m);
    }

    [DockerRequiredFact]
    public async Task Two_unpins_of_one_merchant_both_complete_and_exactly_one_reports_the_removal()
    {
        await using (var seed = CreateContext(_user))
        {
            await new CommittedMerchantPinRepository(seed).AddIfAbsentAsync(
                new CommittedMerchantPin { UserId = _user, MerchantKey = "anytime fitness", DisplayName = "Anytime Fitness" });
        }

        var firstPause = new PauseAfterFirstCommand();
        var secondPause = new PauseAfterFirstCommand();
        await using var firstContext = CreateContext(_user, firstPause);
        await using var secondContext = CreateContext(_user, secondPause);

        var unpinOne = Task.Run(() => new CommittedMerchantPinRepository(firstContext).RemoveAsync(_user, "anytime fitness"));
        var unpinTwo = Task.Run(() => new CommittedMerchantPinRepository(secondContext).RemoveAsync(_user, "anytime fitness"));

        await Task.WhenAll(firstPause.Reached, secondPause.Reached);
        firstPause.Release();
        secondPause.Release();
        var removed = await Task.WhenAll(unpinOne, unpinTwo);

        removed.Count(r => r).Should().Be(1);
        await using var verify = CreateContext(null);
        (await verify.CommittedMerchantPins.IgnoreQueryFilters([OwnerQueryFilter.Name]).CountAsync()).Should().Be(0);
    }
    [DockerRequiredFact]
    public async Task A_sync_write_back_keeps_a_key_rotation_and_a_reauth_that_landed_meanwhile()
    {
        var monobank = new MonobankCredential(_user, [1], [2], [3], 1);
        var trueLayer = new TrueLayerConnection(_user, "bank", "Bank", "reference");
        await using (var seed = CreateContext(null))
        {
            seed.AddRange(monobank, trueLayer);
            await seed.SaveChangesAsync();
        }

        await using var syncContext = CreateContext(null);
        var monobankSync = new MonobankCredentialRepository(syncContext);
        var trueLayerSync = new TrueLayerConnectionRepository(syncContext);
        var readMonobank = (await monobankSync.GetByIdUnscopedAsync(monobank.Id))!;
        var readTrueLayer = (await trueLayerSync.GetByIdUnscopedAsync(trueLayer.Id))!;

        await using (var otherContext = CreateContext(null))
        {
            var rotating = (await new MonobankCredentialRepository(otherContext).GetByIdUnscopedAsync(monobank.Id))!;
            rotating.RotateEncryption([4], [5], [6], 2);
            await new MonobankCredentialRepository(otherContext).UpdateAsync(rotating);

            var reauth = (await new TrueLayerConnectionRepository(otherContext).GetByIdUnscopedAsync(trueLayer.Id))!;
            reauth.BeginReauth("next-reference");
            await new TrueLayerConnectionRepository(otherContext).UpdateAsync(reauth);
        }

        var syncedAt = DateTime.UtcNow;
        readMonobank.LastSyncAt = syncedAt;
        await monobankSync.UpdateAsync(readMonobank);
        readTrueLayer.LastSyncAt = syncedAt;
        await trueLayerSync.UpdateAsync(readTrueLayer);

        await using var verify = CreateContext(null);
        var storedMonobank = (await new MonobankCredentialRepository(verify).GetByIdUnscopedAsync(monobank.Id))!;
        storedMonobank.KeyVersion.Should().Be(2);
        storedMonobank.EncryptedToken.Should().Equal([4]);
        storedMonobank.LastSyncAt.Should().NotBeNull();
        var storedTrueLayer = (await new TrueLayerConnectionRepository(verify).GetByIdUnscopedAsync(trueLayer.Id))!;
        storedTrueLayer.Reference.Should().Be("next-reference");
        storedTrueLayer.Status.Should().Be("CREATED");
        storedTrueLayer.LastSyncAt.Should().NotBeNull();
    }

    [DockerRequiredFact]
    public async Task Two_edits_of_different_counterparty_fields_both_survive()
    {
        var counterparty = new Counterparty { UserId = _user, Name = "Tenant", FlowRole = "investment" };
        await using (var seed = CreateContext(_user))
        {
            seed.Counterparties.Add(counterparty);
            await seed.SaveChangesAsync();
        }

        await using var firstContext = CreateContext(_user);
        await using var secondContext = CreateContext(_user);
        var first = (await firstContext.Counterparties.SingleAsync());
        var second = (await secondContext.Counterparties.SingleAsync());

        second.Name = "New tenant";
        await new CounterpartyRepository(secondContext).UpdateAsync(second);
        first.ExpectedMonthlyInflowAmount = 500m;
        first.ExpectedMonthlyInflowCurrency = "EUR";
        await new CounterpartyRepository(firstContext).UpdateAsync(first);

        await using var verify = CreateContext(_user);
        var stored = await verify.Counterparties.AsNoTracking().SingleAsync();
        stored.Name.Should().Be("New tenant");
        stored.ExpectedMonthlyInflowAmount.Should().Be(500m);
    }

    // Intent: TrueLayer #3 — the startup sweep releases syncs orphaned by a crash, and (connection health, Option B,
    // S2) records nothing against the connection for them.
    [DockerRequiredFact]
    public async Task The_startup_sweep_releases_an_orphaned_sync_and_leaves_one_started_since()
    {
        var degraded = ConnectionHealthPolicy.RecordFailure(
            new ConnectionHealth(), ProviderFailure.Transient("PROVIDER_ERROR"),
            DateTimeOffset.UtcNow, new ConnectionHealthOptions()).Health;
        var orphaned = await SeedRunningSyncAsync(degraded);
        var startedAt = DateTime.UtcNow;
        var fresh = await SeedRunningSyncAsync(new ConnectionHealth());

        await SweepAsync(startedAt);

        await using var verify = CreateContext(null);
        var accounts = new BankAccountRepository(verify);
        var released = (await accounts.GetByIdUnscopedAsync(orphaned.Account))!;
        released.SyncStatus.Should().Be("active");
        released.LastSyncError.Should().BeNull("a reaped sync is not a provider failure");
        released.Health.State.Should().Be(degraded.State);
        (await accounts.GetByIdUnscopedAsync(fresh.Account))!.SyncStatus.Should().Be("syncing");
        var jobs = await verify.SyncJobs.IgnoreQueryFilters([OwnerQueryFilter.Name]).AsNoTracking().ToDictionaryAsync(j => j.Id);
        jobs[orphaned.Job].Status.Should().Be("failed");
        jobs[orphaned.Job].ErrorCode.Should().Be("STALE_JOB_REAPED");
        jobs[fresh.Job].Status.Should().Be("running");
    }

    [DockerRequiredFact]
    public async Task The_startup_sweep_keeps_the_outcome_of_a_sync_that_finishes_while_it_runs()
    {
        var sync = await SeedRunningSyncAsync(new ConnectionHealth());
        Task sweep;

        await using (var finishing = CreateContext(null))
        {
            await using var transaction = await finishing.Database.BeginTransactionAsync();
            var job = await finishing.SyncJobs.IgnoreQueryFilters([OwnerQueryFilter.Name]).SingleAsync(j => j.Id == sync.Job);
            job.MarkSuccess(1, 1);
            await finishing.SaveChangesAsync();

            sweep = Task.Run(() => SweepAsync(DateTime.UtcNow.AddMinutes(1)));
            await LockWait.UntilBlockedOrDoneAsync(_database!.ConnectionString, sweep);
            await transaction.CommitAsync();
        }

        await sweep;

        await using var verify = CreateContext(null);
        (await verify.SyncJobs.IgnoreQueryFilters([OwnerQueryFilter.Name]).AsNoTracking().SingleAsync())
            .Status.Should().Be("success");
    }

    [DockerRequiredFact]
    public async Task A_category_that_moved_into_a_money_flow_while_being_edited_is_judged_again()
    {
        var account = new BankAccount(
            _user, $"ext-{Guid.NewGuid():N}", "Bank", "checking", "1234", "Owner", "UAH", _user, "monobank");
        var transaction = new Transaction(account.Id, _user, 10m, DateTime.UtcNow, "shop", "hash");
        await using (var seed = CreateContext(null))
        {
            seed.AddRange(account, transaction);
            await seed.SaveChangesAsync();
        }

        var pause = new PauseAfterFirstCommand();
        await using var editContext = CreateContext(_user, pause);
        var edit = Task.Run(() => new RecategorizeTransactionCommandHandler(
                new TransactionRepository(editContext),
                Mock.Of<ICategoryReadService>(c => c.GetAllAsync(It.IsAny<CancellationToken>()) ==
                    Task.FromResult<IReadOnlyList<Category>>(new List<Category> { new() { Key = "GENERAL_SERVICES" } })),
                Mock.Of<IAuditTrail>())
            .Handle(new RecategorizeTransactionCommand(_user, transaction.Id, "GENERAL_SERVICES", default), CancellationToken.None));

        await pause.Reached;
        await using (var syncContext = CreateContext(_user))
        {
            var repository = new TransactionRepository(syncContext);
            (await repository.TryMoveCategoryAsync(transaction.Id, null, "INCOME")).Should().BeTrue();
        }

        pause.Release();
        var result = await edit;

        result.Outcome.Should().Be(RecategorizeOutcome.FlowCategory);
        await using var verify = CreateContext(null);
        (await verify.Transactions.IgnoreQueryFilters([OwnerQueryFilter.Name]).AsNoTracking().SingleAsync())
            .MerchantCategory.Should().Be("INCOME");
    }

    private async Task<(Guid Account, Guid Job)> SeedRunningSyncAsync(ConnectionHealth health)
    {
        var account = new BankAccount(
            _user, $"ext-{Guid.NewGuid():N}", "Bank", "checking", "1234", "Owner", "UAH", _user, "monobank");
        account.ApplyHealth(health);
        var job = new SyncJob(account.Id, _user);
        job.MarkRunning();
        await using var seed = CreateContext(null);
        seed.AddRange(account, job);
        await seed.SaveChangesAsync();
        // Claimed as a sync claims it, so the account carries the claim's own timestamp.
        await new BankAccountRepository(seed).TryClaimSyncUnscopedAsync(account.Id);
        return (account.Id, job.Id);
    }

    private async Task SweepAsync(DateTime startedAt)
    {
        await using var context = CreateContext(null);
        await new StaleSyncReaperJob(
                new SyncJobRepository(context), new BankAccountRepository(context), NullLogger<StaleSyncReaperJob>.Instance)
            .ExecuteAsync(startedAt);
    }
}
