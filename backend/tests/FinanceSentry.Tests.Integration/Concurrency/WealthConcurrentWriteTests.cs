namespace FinanceSentry.Tests.Integration.Concurrency;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Wealth.Application.Services;
using FinanceSentry.Modules.Wealth.Domain;
using FinanceSentry.Modules.Wealth.Domain.Repositories;
using FinanceSentry.Modules.Wealth.Infrastructure.Persistence;
using FinanceSentry.Modules.Wealth.Infrastructure.Persistence.Repositories;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

/// <summary>
/// Issue #1629: a split backfill that read a snapshot before it was refreshed, and a net-worth snapshot written by a
/// job that finished after a newer one. Real Postgres: the guards are
/// WHERE clauses.
/// </summary>
[Trait("Category", "Integration")]
public sealed class WealthConcurrentWriteTests : IAsyncLifetime
{
    private static readonly DateOnly Day = new(2026, 7, 8);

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

    private WealthDbContext CreateContext(Guid? actingUser, PauseAfterFirstCommand? pause = null)
    {
        var options = new DbContextOptionsBuilder<WealthDbContext>().UseNpgsql(_database!.ConnectionString);
        if (pause is not null)
            options.AddInterceptors(pause);
        return new WealthDbContext(options.Options, new FixedCurrentUser(actingUser));
    }

    private NetWorthSnapshot Snapshot(decimal total, DateTimeOffset takenAt, decimal? cash = null) => new()
    {
        Id = Guid.NewGuid(),
        UserId = _user,
        SnapshotDate = Day,
        BankingTotal = total,
        TotalNetWorth = total,
        Currency = "USD",
        TakenAt = takenAt,
        CashTotal = cash,
        BrokerageInvested = cash is null ? null : 0m,
        CryptoInvested = cash is null ? null : 0m,
    };

    private async Task<NetWorthSnapshot> StoredSnapshotAsync()
    {
        await using var verify = CreateContext(null);
        return await verify.NetWorthSnapshots.IgnoreQueryFilters([OwnerQueryFilter.Name]).AsNoTracking().SingleAsync();
    }

    [DockerRequiredFact]
    public async Task A_split_backfill_that_read_a_snapshot_does_not_overwrite_the_split_it_was_refreshed_with()
    {
        await using (var seed = CreateContext(null))
        {
            await new NetWorthSnapshotRepository(seed).UpsertAsync(Snapshot(1_000m, DateTimeOffset.UtcNow.AddHours(-2)));
        }

        var backfillPause = new PauseAfterFirstCommand();
        await using var backfillContext = CreateContext(null, backfillPause);
        var backfill = Task.Run(() => new NetWorthSnapshotRepository(backfillContext)
            .FillMissingSplitAsync(_user, [new NetWorthSplit(Day, CashTotal: 400m, BrokerageInvested: 300m, CryptoInvested: 300m)]));

        await backfillPause.Reached;
        await using (var refreshContext = CreateContext(null))
        {
            await new NetWorthSnapshotRepository(refreshContext)
                .UpsertAsync(Snapshot(1_000m, DateTimeOffset.UtcNow, cash: 900m));
        }

        backfillPause.Release();
        await backfill;

        var stored = await StoredSnapshotAsync();
        stored.CashTotal.Should().Be(900m, "the refresh landed after the backfill read the row");
        stored.BrokerageInvested.Should().Be(0m);
    }

    [DockerRequiredFact]
    public async Task A_split_backfill_fills_the_columns_a_snapshot_still_has_empty()
    {
        await using (var seed = CreateContext(null))
        {
            await new NetWorthSnapshotRepository(seed).UpsertAsync(Snapshot(1_000m, DateTimeOffset.UtcNow));
        }

        await using var backfillContext = CreateContext(null);
        var changed = await new NetWorthSnapshotRepository(backfillContext)
            .FillMissingSplitAsync(_user, [new NetWorthSplit(Day, CashTotal: 400m, BrokerageInvested: 300m, CryptoInvested: 300m)]);

        changed.Should().Be(1);
        var stored = await StoredSnapshotAsync();
        (stored.CashTotal, stored.BrokerageInvested, stored.CryptoInvested).Should().Be((400m, 300m, 300m));
    }

    [DockerRequiredFact]
    public async Task A_snapshot_taken_before_the_stored_one_leaves_it_as_it_is()
    {
        var newer = DateTimeOffset.UtcNow;
        await using (var first = CreateContext(null))
        {
            await new NetWorthSnapshotRepository(first).UpsertAsync(Snapshot(2_000m, newer));
        }

        await using (var slowJob = CreateContext(null))
        {
            await new NetWorthSnapshotRepository(slowJob).UpsertAsync(Snapshot(1_500m, newer.AddMinutes(-10)));
        }

        (await StoredSnapshotAsync()).TotalNetWorth.Should().Be(2_000m);
    }

    [DockerRequiredFact]
    public async Task A_snapshot_with_sources_taken_before_the_stored_one_leaves_its_sources_alone()
    {
        var newer = DateTimeOffset.UtcNow;
        var newerSource = new NetWorthSnapshotSource { SourceId = "banking", Kind = EconomyKind.Bank, Total = 2_000m };
        await using (var first = CreateContext(null))
        {
            await new NetWorthSnapshotRepository(first).UpsertWithSourcesAsync(Snapshot(2_000m, newer), [newerSource]);
        }

        var olderSource = new NetWorthSnapshotSource { SourceId = "banking", Kind = EconomyKind.Bank, Total = 1_500m };
        await using (var slowJob = CreateContext(null))
        {
            await new NetWorthSnapshotRepository(slowJob)
                .UpsertWithSourcesAsync(Snapshot(1_500m, newer.AddMinutes(-10)), [olderSource]);
        }

        var stored = await StoredSnapshotAsync();
        stored.TotalNetWorth.Should().Be(2_000m);
        await using var verify = CreateContext(null);
        var sources = await new NetWorthSnapshotRepository(verify).GetSourcesUnscopedAsync(_user, [stored.Id]);
        sources.Should().ContainSingle().Which.Total.Should().Be(2_000m);
    }

    [DockerRequiredFact]
    public async Task A_snapshot_read_before_the_stored_one_but_persisted_after_it_leaves_it_as_it_is()
    {
        var earlierRead = DateTimeOffset.UtcNow.AddMinutes(-5);
        var laterRead = DateTimeOffset.UtcNow.AddMinutes(-1);

        // The run that read the book later persists first; the one that read it earlier persists last.
        await PersistAsync(new NetWorthSnapshotData(Day, BankingTotal: 2_000m, BrokerageTotal: 0m, CryptoTotal: 0m, TakenAt: laterRead));
        await PersistAsync(new NetWorthSnapshotData(Day, BankingTotal: 1_500m, BrokerageTotal: 0m, CryptoTotal: 0m, TakenAt: earlierRead));

        (await StoredSnapshotAsync()).TotalNetWorth.Should().Be(2_000m);
    }

    private async Task PersistAsync(NetWorthSnapshotData data)
    {
        await using var context = CreateContext(null);
        await new NetWorthSnapshotService(new NetWorthSnapshotRepository(context)).PersistSnapshotAsync(_user, data);
    }
}
