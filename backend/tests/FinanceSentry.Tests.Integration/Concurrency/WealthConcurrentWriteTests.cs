namespace FinanceSentry.Tests.Integration.Concurrency;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Infrastructure.Encryption;
using Microsoft.Extensions.Options;
using FinanceSentry.Modules.Wealth.Application.Commands;
using FinanceSentry.Modules.Wealth.Domain;
using FinanceSentry.Modules.Wealth.Domain.Repositories;
using FinanceSentry.Modules.Wealth.Infrastructure.Persistence;
using FinanceSentry.Modules.Wealth.Infrastructure.Persistence.Repositories;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

/// <summary>
/// Issue #1629: two first saves of one person's tax profile, a split backfill that read a snapshot before it was
/// refreshed, and a net-worth snapshot written by a job that finished after a newer one. Real Postgres: the guards
/// are a unique index and WHERE clauses.
/// </summary>
[Trait("Category", "Integration")]
public sealed class WealthConcurrentWriteTests : IAsyncLifetime
{
    private static readonly DateOnly Day = new(2026, 7, 8);

    private static readonly CredentialEncryptionService Encryption = new(Options.Create(new EncryptionOptions
    {
        CurrentKeyVersion = 1,
        Keys = new Dictionary<int, string> { [1] = "MDEyMzQ1Njc4OWFiY2RlZjAxMjM0NTY3ODlhYmNkZWY=" },
    }));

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
        return new WealthDbContext(options.Options, new FixedCurrentUser(actingUser), Encryption);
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
    public async Task Two_first_saves_of_a_tax_profile_both_succeed_and_leave_one_row()
    {
        var firstPause = new PauseAfterFirstCommand();
        var secondPause = new PauseAfterFirstCommand();
        await using var firstContext = CreateContext(_user, firstPause);
        await using var secondContext = CreateContext(_user, secondPause);

        var saveOne = Task.Run(() => new UpsertTaxProfileCommandHandler(new TaxProfileRepository(firstContext))
            .Handle(new UpsertTaxProfileCommand(_user, new TaxProfileInput("DE", null, null)), CancellationToken.None));
        var saveTwo = Task.Run(() => new UpsertTaxProfileCommandHandler(new TaxProfileRepository(secondContext))
            .Handle(new UpsertTaxProfileCommand(_user, new TaxProfileInput("UK", null, null)), CancellationToken.None));

        await Task.WhenAll(firstPause.Reached, secondPause.Reached);
        firstPause.Release();
        secondPause.Release();
        await Task.WhenAll(saveOne, saveTwo);

        await using var verify = CreateContext(null);
        var rows = await verify.TaxProfiles.IgnoreQueryFilters([OwnerQueryFilter.Name]).AsNoTracking().ToListAsync();
        rows.Should().ContainSingle();
        rows[0].Jurisdiction.Should().BeOneOf("DE", "UK");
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
    public async Task Two_deletes_of_one_income_source_career_event_or_tax_profile_both_complete()
    {
        var income = IncomeSource.Create(
            _user, IncomeKind.Salary, "Salary", 1_000m, "EUR", IncomeCadence.Monthly, IncomeBasis.Net, Day, null);
        var career = CareerEvent.Create(_user, CareerEventKind.IncomeStep, Day, null, "Raise", 100m, "EUR", null);
        var profile = TaxProfile.Create(_user, "DE", null, null);
        await using (var seed = CreateContext(_user))
        {
            seed.AddRange(income, career, profile);
            await seed.SaveChangesAsync();
        }

        await using var first = CreateContext(_user);
        await using var second = CreateContext(_user);
        var firstIncome = (await new IncomeSourceRepository(first).GetAsync(_user, income.Id))!;
        var secondIncome = (await new IncomeSourceRepository(second).GetAsync(_user, income.Id))!;
        var firstCareer = (await new CareerEventRepository(first).GetAsync(_user, career.Id))!;
        var secondCareer = (await new CareerEventRepository(second).GetAsync(_user, career.Id))!;
        var firstProfile = (await new TaxProfileRepository(first).GetAsync(_user))!;
        var secondProfile = (await new TaxProfileRepository(second).GetAsync(_user))!;

        await new IncomeSourceRepository(first).RemoveAsync(firstIncome);
        await new IncomeSourceRepository(second).RemoveAsync(secondIncome);
        await new CareerEventRepository(first).RemoveAsync(firstCareer);
        await new CareerEventRepository(second).RemoveAsync(secondCareer);
        await new TaxProfileRepository(first).RemoveAsync(firstProfile);
        await new TaxProfileRepository(second).RemoveAsync(secondProfile);

        await using var verify = CreateContext(_user);
        (await verify.IncomeSources.CountAsync(), await verify.CareerEvents.CountAsync(), await verify.TaxProfiles.CountAsync())
            .Should().Be((0, 0, 0));
    }
}
