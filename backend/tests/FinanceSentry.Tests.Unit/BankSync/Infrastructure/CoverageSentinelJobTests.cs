namespace FinanceSentry.Tests.Unit.BankSync.Infrastructure;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Modules.BankSync.Infrastructure.Jobs;
using FinanceSentry.Modules.BankSync.Infrastructure.Persistence;
using FinanceSentry.Modules.BankSync.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;

/// <summary>
/// The coverage sentinel (#1238). The regression is the Revolut shape: steady card spend through August, then it stops
/// (~2026-09-07 is the first empty week) while the syncs keep succeeding.
/// </summary>
public class CoverageSentinelJobTests
{
    private static readonly DateTimeOffset Today = new(2026, 9, 22, 4, 0, 0, TimeSpan.Zero);
    private readonly FakeTimeProvider _time = new(Today);
    private readonly Mock<IAlertGeneratorService> _alerts = new();
    private readonly BankSyncDbContext _db = new(
        new DbContextOptionsBuilder<BankSyncDbContext>().UseInMemoryDatabase($"coverage-{Guid.NewGuid():N}").Options,
        NoCurrentUser.Instance);

    private CoverageSentinelJob Job(params Guid[] closedUsers) =>
        new(_db, new StubClosedAccountsReader(closedUsers), _alerts.Object, _time, NullLogger<CoverageSentinelJob>.Instance);

    private BankAccount AddAccount(Guid userId, string currency = "EUR", bool recentSuccessfulSync = true)
    {
        var account = new BankAccount(userId, Guid.NewGuid().ToString(), "Revolut", "current", "3725", "Owner", currency,
            Guid.NewGuid(), "truelayer");
        _db.BankAccounts.Add(account);
        _db.SyncJobs.Add(new SyncJob(account.Id, userId)
        {
            Status = recentSuccessfulSync ? "success" : "failed",
            StartedAt = Today.UtcDateTime.AddHours(-3),
            CompletedAt = Today.UtcDateTime.AddHours(-3),
        });
        return account;
    }

    /// <summary>Daily card spend of <paramref name="perDay"/> from <paramref name="from"/> to <paramref name="to"/> inclusive.</summary>
    private void Spend(BankAccount account, DateTime from, DateTime to, decimal perDay, string category = "FOOD_AND_DRINK")
    {
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            var tx = new Transaction(account.Id, account.UserId, perDay, d.AddHours(12), "card", Guid.NewGuid().ToString())
            {
                MerchantCategory = category,
                TransactionType = "debit",
                IsActive = true,
            };
            tx.ValidateInvariants();
            _db.Transactions.Add(tx);
        }
    }

    private static readonly DateTime Start = new(2026, 5, 4, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Revolut_shape_steady_spend_then_silence_with_working_syncs_fires_and_records_a_hole()
    {
        var userId = Guid.NewGuid();
        var account = AddAccount(userId);
        Spend(account, Start, new DateTime(2026, 9, 6, 0, 0, 0, DateTimeKind.Utc), 25m); // through Sunday before 09-07
        await _db.SaveChangesAsync();

        await Job().ExecuteAsync();

        _alerts.Verify(a => a.GenerateCoverageGapAlertAsync(
            userId, account.Id, "Revolut ···3725", 2, It.Is<decimal>(b => b > 100m), It.IsAny<CancellationToken>()), Times.Once);
        var hole = await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).SingleAsync();
        Assert.Equal(account.Id, hole.AccountId);
        Assert.Equal(new DateOnly(2026, 9, 7), hole.From);
        Assert.Null(hole.To);

        var reader = new CoverageHoleReader(_db);
        var holes = await reader.GetHolesAsync(userId, new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30));
        Assert.Single(holes);
        Assert.True(holes[0].Covers(new DateOnly(2026, 9, 20)));
        Assert.False(holes[0].Covers(new DateOnly(2026, 9, 6)));
        Assert.Empty(await reader.GetHolesAsync(userId, new DateOnly(2026, 5, 1), new DateOnly(2026, 9, 6)));
        Assert.Empty(await reader.GetHolesAsync(Guid.NewGuid(), new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30)));
    }

    [Fact]
    public async Task A_second_run_does_not_stack_a_second_hole_or_alert()
    {
        var account = AddAccount(Guid.NewGuid());
        Spend(account, Start, new DateTime(2026, 9, 6, 0, 0, 0, DateTimeKind.Utc), 25m);
        await _db.SaveChangesAsync();

        await Job().ExecuteAsync();
        await Job().ExecuteAsync();

        Assert.Equal(1, await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).CountAsync());
        _alerts.Verify(a => a.GenerateCoverageGapAlertAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<decimal>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Syncs_that_are_not_succeeding_are_a_different_alert_not_a_gap()
    {
        var account = AddAccount(Guid.NewGuid(), recentSuccessfulSync: false);
        Spend(account, Start, new DateTime(2026, 9, 6, 0, 0, 0, DateTimeKind.Utc), 25m);
        await _db.SaveChangesAsync();

        await Job().ExecuteAsync();

        Assert.Empty(await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).ToListAsync());
    }

    [Fact]
    public async Task Spend_that_keeps_flowing_does_not_fire()
    {
        var account = AddAccount(Guid.NewGuid());
        Spend(account, Start, new DateTime(2026, 9, 20, 0, 0, 0, DateTimeKind.Utc), 25m);
        await _db.SaveChangesAsync();

        await Job().ExecuteAsync();

        Assert.Empty(await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).ToListAsync());
    }

    [Fact]
    public async Task Only_day_to_day_categories_count_as_the_spend_that_stopped()
    {
        var account = AddAccount(Guid.NewGuid());
        Spend(account, Start, new DateTime(2026, 9, 6, 0, 0, 0, DateTimeKind.Utc), 25m, "RENT_AND_UTILITIES");
        await _db.SaveChangesAsync();

        await Job().ExecuteAsync();

        Assert.Empty(await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).ToListAsync());
    }

    [Fact]
    public async Task A_closed_account_is_not_watched()
    {
        var userId = Guid.NewGuid();
        var account = AddAccount(userId);
        Spend(account, Start, new DateTime(2026, 9, 6, 0, 0, 0, DateTimeKind.Utc), 25m);
        await _db.SaveChangesAsync();

        await Job(userId).ExecuteAsync();

        Assert.Empty(await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).ToListAsync());
    }

    [Fact]
    public async Task Spend_in_another_currency_is_converted_before_it_is_compared()
    {
        // 25 UAH a day is under a dollar: nowhere near the baseline floor, so it is not "spend that used to flow".
        var account = AddAccount(Guid.NewGuid(), "UAH");
        Spend(account, Start, new DateTime(2026, 9, 6, 0, 0, 0, DateTimeKind.Utc), 25m);
        await _db.SaveChangesAsync();

        await Job().ExecuteAsync();

        Assert.Empty(await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).ToListAsync());
    }

    [Fact]
    public async Task The_hole_closes_and_the_alert_resolves_when_spend_flows_again()
    {
        var userId = Guid.NewGuid();
        var account = AddAccount(userId);
        Spend(account, Start, new DateTime(2026, 9, 6, 0, 0, 0, DateTimeKind.Utc), 25m);
        await _db.SaveChangesAsync();
        await Job().ExecuteAsync();

        // Weeks of 09-21 and 09-28 both back to normal.
        Spend(account, new DateTime(2026, 9, 21, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 10, 4, 0, 0, 0, DateTimeKind.Utc), 25m);
        _db.SyncJobs.Add(new SyncJob(account.Id, userId)
        {
            Status = "success", StartedAt = Today.UtcDateTime.AddDays(15), CompletedAt = Today.UtcDateTime.AddDays(15),
        });
        await _db.SaveChangesAsync();
        _time.SetUtcNow(Today.AddDays(15)); // 2026-10-07

        await Job().ExecuteAsync();

        var hole = await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).SingleAsync();
        Assert.Equal(new DateOnly(2026, 9, 20), hole.To);
        _alerts.Verify(a => a.ResolveCoverageGapAlertAsync(userId, account.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task One_stray_purchase_week_does_not_close_the_hole()
    {
        var userId = Guid.NewGuid();
        var account = AddAccount(userId);
        Spend(account, Start, new DateTime(2026, 9, 6, 0, 0, 0, DateTimeKind.Utc), 25m);
        await _db.SaveChangesAsync();
        await Job().ExecuteAsync();

        // Only the week of 09-28 is back to normal; the week of 09-21 stayed quiet.
        Spend(account, new DateTime(2026, 9, 28, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 10, 4, 0, 0, 0, DateTimeKind.Utc), 25m);
        _db.SyncJobs.Add(new SyncJob(account.Id, userId)
        {
            Status = "success", StartedAt = Today.UtcDateTime.AddDays(15), CompletedAt = Today.UtcDateTime.AddDays(15),
        });
        await _db.SaveChangesAsync();
        _time.SetUtcNow(Today.AddDays(15)); // 2026-10-07

        await Job().ExecuteAsync();

        Assert.Null((await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).SingleAsync()).To);
        _alerts.Verify(a => a.ResolveCoverageGapAlertAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_failing_resolve_leaves_the_hole_open_so_the_next_run_retries()
    {
        var userId = Guid.NewGuid();
        var account = AddAccount(userId);
        Spend(account, Start, new DateTime(2026, 9, 6, 0, 0, 0, DateTimeKind.Utc), 25m);
        await _db.SaveChangesAsync();
        await Job().ExecuteAsync();

        Spend(account, new DateTime(2026, 9, 21, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 10, 4, 0, 0, 0, DateTimeKind.Utc), 25m);
        _db.SyncJobs.Add(new SyncJob(account.Id, userId)
        {
            Status = "success", StartedAt = Today.UtcDateTime.AddDays(15), CompletedAt = Today.UtcDateTime.AddDays(15),
        });
        await _db.SaveChangesAsync();
        _time.SetUtcNow(Today.AddDays(15));
        _alerts.Setup(a => a.ResolveCoverageGapAlertAsync(userId, account.Id, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("alerts down"));

        await Job().ExecuteAsync();
        Assert.Null((await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).SingleAsync()).To);

        _alerts.Reset();
        await Job().ExecuteAsync();

        Assert.Equal(new DateOnly(2026, 9, 20), (await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).SingleAsync()).To);
        _alerts.Verify(a => a.ResolveCoverageGapAlertAsync(userId, account.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_hole_closes_and_its_alert_resolves_once_the_account_or_its_person_is_closed(bool closeThePerson)
    {
        var userId = Guid.NewGuid();
        var account = AddAccount(userId);
        Spend(account, Start, new DateTime(2026, 9, 6, 0, 0, 0, DateTimeKind.Utc), 25m);
        await _db.SaveChangesAsync();
        await Job().ExecuteAsync();
        Assert.Null((await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).SingleAsync()).To);

        if (!closeThePerson)
        {
            account.Retire(Today, "closed by the bank");
            await _db.SaveChangesAsync();
        }

        await (closeThePerson ? Job(userId) : Job()).ExecuteAsync();

        // Today's latest complete week is 09-14..09-20: the hole ends with it.
        Assert.Equal(new DateOnly(2026, 9, 20), (await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).SingleAsync()).To);
        _alerts.Verify(a => a.ResolveCoverageGapAlertAsync(userId, account.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task One_accounts_failure_does_not_drop_another_accounts_close()
    {
        var failingUser = Guid.NewGuid();
        var failing = AddAccount(failingUser);
        var retiredUser = Guid.NewGuid();
        var retired = AddAccount(retiredUser);
        Spend(failing, Start, new DateTime(2026, 9, 6, 0, 0, 0, DateTimeKind.Utc), 25m);
        Spend(retired, Start, new DateTime(2026, 9, 6, 0, 0, 0, DateTimeKind.Utc), 25m);
        await _db.SaveChangesAsync();
        await Job().ExecuteAsync();

        // The first account's spend is back but resolving its alert fails; the second account is retired, so its hole
        // closes in the same run after that failure.
        Spend(failing, new DateTime(2026, 9, 21, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 10, 4, 0, 0, 0, DateTimeKind.Utc), 25m);
        _db.SyncJobs.Add(new SyncJob(failing.Id, failingUser)
        {
            Status = "success", StartedAt = Today.UtcDateTime.AddDays(15), CompletedAt = Today.UtcDateTime.AddDays(15),
        });
        retired.Retire(Today, "closed by the bank");
        await _db.SaveChangesAsync();
        _time.SetUtcNow(Today.AddDays(15)); // 2026-10-07: latest complete week 09-28..10-04
        _alerts.Setup(a => a.ResolveCoverageGapAlertAsync(failingUser, failing.Id, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("alerts down"));

        await Job().ExecuteAsync();

        var holes = await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).AsNoTracking().ToListAsync();
        Assert.Null(holes.Single(h => h.AccountId == failing.Id).To);
        Assert.Equal(new DateOnly(2026, 10, 4), holes.Single(h => h.AccountId == retired.Id).To);
    }

    [Fact]
    public async Task A_still_quiet_account_keeps_its_hole_open()
    {
        var userId = Guid.NewGuid();
        var account = AddAccount(userId);
        Spend(account, Start, new DateTime(2026, 9, 6, 0, 0, 0, DateTimeKind.Utc), 25m);
        await _db.SaveChangesAsync();
        await Job().ExecuteAsync();

        await Job().ExecuteAsync();

        Assert.Null((await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).SingleAsync()).To);
        _alerts.Verify(a => a.ResolveCoverageGapAlertAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static DateTime Day(int month, int day) => new(2026, month, day, 0, 0, 0, DateTimeKind.Utc);

    private async Task AdvanceToOctoberWithSuccessfulSyncsAsync(params BankAccount[] accounts)
    {
        foreach (var a in accounts)
            _db.SyncJobs.Add(new SyncJob(a.Id, a.UserId)
            {
                Status = "success", StartedAt = Today.UtcDateTime.AddDays(15), CompletedAt = Today.UtcDateTime.AddDays(15),
            });
        await _db.SaveChangesAsync();
        _time.SetUtcNow(Today.AddDays(15)); // 2026-10-07, latest complete week starts 09-28
    }

    [Fact]
    public async Task Spend_that_moved_to_another_account_of_the_same_person_opens_no_hole()
    {
        var userId = Guid.NewGuid();
        var current = AddAccount(userId);
        var card = AddAccount(userId);
        Spend(current, Start, Day(9, 6), 25m);
        Spend(card, Day(8, 31), Day(9, 20), 25m); // carries the same weekly spend from the week the current account stops
        await _db.SaveChangesAsync();

        await Job().ExecuteAsync();

        Assert.Empty(await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).ToListAsync());
        _alerts.Verify(a => a.GenerateCoverageGapAlertAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<decimal>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Another_persons_spend_is_not_a_carrier()
    {
        var current = AddAccount(Guid.NewGuid());
        var strangersCard = AddAccount(Guid.NewGuid());
        Spend(current, Start, Day(9, 6), 25m);
        Spend(strangersCard, Day(8, 31), Day(9, 20), 25m);
        await _db.SaveChangesAsync();

        await Job().ExecuteAsync();

        var hole = await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).SingleAsync();
        Assert.Equal(current.Id, hole.AccountId);
    }

    [Fact]
    public async Task An_open_hole_closes_the_week_before_another_account_of_the_person_starts_carrying_the_spend()
    {
        var userId = Guid.NewGuid();
        var current = AddAccount(userId);
        var card = AddAccount(userId);
        Spend(current, Start, Day(9, 6), 25m);
        await _db.SaveChangesAsync();
        await Job().ExecuteAsync();
        Assert.Null((await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).SingleAsync()).To);

        Spend(card, Day(9, 14), Day(10, 4), 25m); // two normal weeks, 09-14 and 09-21, before the latest complete week
        await AdvanceToOctoberWithSuccessfulSyncsAsync(current, card);

        await Job().ExecuteAsync();

        var hole = await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).SingleAsync();
        Assert.Equal(new DateOnly(2026, 9, 13), hole.To);
        _alerts.Verify(a => a.ResolveCoverageGapAlertAsync(userId, current.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task An_open_hole_stays_open_when_only_another_persons_account_carries_the_spend()
    {
        var current = AddAccount(Guid.NewGuid());
        var strangersCard = AddAccount(Guid.NewGuid());
        Spend(current, Start, Day(9, 6), 25m);
        await _db.SaveChangesAsync();
        await Job().ExecuteAsync();

        Spend(strangersCard, Day(9, 14), Day(10, 4), 25m);
        await AdvanceToOctoberWithSuccessfulSyncsAsync(current, strangersCard);

        await Job().ExecuteAsync();

        Assert.Null((await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).SingleAsync(h => h.AccountId == current.Id)).To);
    }

    [Fact]
    public async Task A_quiet_run_whose_hole_already_closed_is_not_opened_again()
    {
        var userId = Guid.NewGuid();
        var current = AddAccount(userId);
        var card = AddAccount(userId);
        Spend(current, Start, Day(9, 6), 25m);
        await _db.SaveChangesAsync();
        await Job().ExecuteAsync();
        Spend(card, Day(9, 14), Day(10, 4), 25m);
        await AdvanceToOctoberWithSuccessfulSyncsAsync(current, card);
        await Job().ExecuteAsync(); // closes the hole at 09-13

        await Job().ExecuteAsync();

        var holes = await _db.CoverageHoles.IgnoreQueryFilters([OwnerQueryFilter.Name]).ToListAsync();
        Assert.Single(holes);
        Assert.NotNull(holes[0].To);
        _alerts.Verify(a => a.GenerateCoverageGapAlertAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<decimal>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
