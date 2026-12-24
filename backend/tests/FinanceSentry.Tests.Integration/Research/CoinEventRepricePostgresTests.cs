namespace FinanceSentry.Tests.Integration.Research;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Infrastructure.Persistence;
using FinanceSentry.Modules.Research.Infrastructure.Persistence.Repositories;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

/// <summary>
/// The repair for coin events stamped at the fund that shares the coin's symbol, against real Postgres: the dry run
/// writes nothing (not even the backup table), apply backs each original up before giving its subject leg the dollar
/// pair's price at 00:00 UTC on the event's day and leaves its live SPY leg alone, a second apply changes nothing and
/// keeps the original once, undo puts the original back, and only stamped events of a coin subject are touched. The
/// closes are the Yahoo chart endpoint's readings of 14-16 December 2026. An event at 10:00 UTC on the 15th, before the
/// US open, was stamped at the 14th's closes: ETH (the Grayscale Ethereum Mini Trust ETF) 13.66 and SPY 697.43.
/// ETH-USD's bar of the 14th closed at 1383.4368, its price at midnight UTC going into the 15th.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CoinEventRepricePostgresTests : IAsyncLifetime
{
    private const decimal FundStamp = 13.66m;
    private const decimal PairAtMidnight = 1383.4368m;
    private const decimal StampedBenchmark = 697.43m;

    private static readonly DateTimeOffset EventAt = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private readonly Guid _owner = Guid.NewGuid();
    private TestDatabase? _database;

    public async Task InitializeAsync()
    {
        _database = await PostgresServer.Postgres14.CreateDatabaseAsync();
        await using var setup = CreateContext();
        await setup.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    [DockerRequiredFact]
    public async Task A_dry_run_reports_the_reprice_and_writes_nothing()
    {
        var fundPriced = await SeedAsync(Stamped("ETH", FundStamp));

        var report = await RepairAsync(apply: false);

        var row = report.Rows.Should().ContainSingle().Subject;
        row.Status.Should().Be(CoinEventRepriceStatus.Pending);
        row.Symbol.Should().Be("ETH-USD");
        row.OldSubjectPrice.Should().Be(FundStamp);
        row.NewSubjectPrice.Should().Be(PairAtMidnight);
        report.Applied.Should().BeFalse();
        (await EventAsync(fundPriced)).SubjectPrice.Should().Be(FundStamp);
        (await BackupExistsAsync()).Should().BeFalse();
    }

    [DockerRequiredFact]
    public async Task Apply_backs_the_original_up_then_reprices_and_a_second_apply_changes_nothing()
    {
        var fundPriced = await SeedAsync(Stamped("ETH", FundStamp));

        var first = await RepairAsync(apply: true);
        var second = await RepairAsync(apply: true);

        first.Applied.Should().BeTrue();
        first.Pending.Should().Be(1);
        var repriced = await EventAsync(fundPriced);
        repriced.SubjectPrice.Should().Be(PairAtMidnight);
        repriced.BenchmarkPrice.Should().Be(StampedBenchmark, "the SPY leg was quoted live at the event and is not the bug");
        repriced.Ticker.Should().Be("ETH");
        second.Applied.Should().BeFalse();
        second.Rows.Should().ContainSingle().Which.Status.Should().Be(CoinEventRepriceStatus.Unchanged);
        (await BackedUpSubjectPricesAsync()).Should().Equal(FundStamp);
    }

    [DockerRequiredFact]
    public async Task Undo_puts_the_original_prices_back()
    {
        var fundPriced = await SeedAsync(Stamped("ETH", FundStamp));
        await RepairAsync(apply: true);

        int restored;
        await using (var db = CreateContext())
        {
            restored = await Service(db).UndoAsync();
        }

        restored.Should().Be(1);
        var undone = await EventAsync(fundPriced);
        undone.SubjectPrice.Should().Be(FundStamp);
        undone.BenchmarkPrice.Should().Be(StampedBenchmark);
        undone.PricesPending.Should().BeFalse();
    }

    [DockerRequiredFact]
    public async Task Undo_after_only_a_dry_run_restores_nothing()
    {
        var fundPriced = await SeedAsync(Stamped("ETH", FundStamp));
        await RepairAsync(apply: false);

        int restored;
        await using (var db = CreateContext())
        {
            restored = await Service(db).UndoAsync();
        }

        restored.Should().Be(0);
        (await EventAsync(fundPriced)).SubjectPrice.Should().Be(FundStamp);
    }

    [DockerRequiredFact]
    public async Task A_stock_event_a_pending_coin_event_and_a_coin_event_with_no_close_yet_are_left_alone()
    {
        var stock = await SeedAsync(Stamped("MU", 743.26m));
        var pending = Stamped("ETH", FundStamp);
        pending.SubjectPrice = null;
        pending.BenchmarkPrice = null;
        pending.PricesPending = true;
        await SeedAsync(pending);
        var noCloseYet = Stamped("ETH", 15.02m);
        noCloseYet.Timestamp = new DateTimeOffset(2026, 12, 25, 15, 0, 0, TimeSpan.Zero);
        await SeedAsync(noCloseYet);

        var report = await RepairAsync(apply: true);

        report.Rows.Should().ContainSingle().Which.Status.Should().Be(CoinEventRepriceStatus.Unpriced);
        report.Applied.Should().BeFalse();
        (await EventAsync(stock)).SubjectPrice.Should().Be(743.26m);
        (await EventAsync(pending)).PricesPending.Should().BeTrue();
        (await EventAsync(noCloseYet)).SubjectPrice.Should().Be(15.02m);
        (await BackupExistsAsync()).Should().BeFalse();
    }

    private ResearchDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ResearchDbContext>().UseNpgsql(_database!.ConnectionString).Options,
            new FixedCurrentUser(null));

    private static CoinEventRepriceService Service(ResearchDbContext db)
    {
        var coins = new Mock<ICoinSymbolReader>();
        coins.Setup(c => c.ReadAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<string>(["ETH"], StringComparer.OrdinalIgnoreCase));
        return new CoinEventRepriceService(db, new ThesisEventRepository(db), coins.Object, new DecemberCloses());
    }

    private async Task<CoinEventRepriceReport> RepairAsync(bool apply)
    {
        await using var db = CreateContext();
        return await Service(db).RepairAsync(apply);
    }

    private ThesisEvent Stamped(string ticker, decimal subjectPrice) => new()
    {
        UserId = _owner,
        SubjectType = ThesisSubjectType.Thesis,
        SubjectId = Guid.NewGuid(),
        Ticker = ticker,
        EventType = ThesisEventType.Created,
        Timestamp = EventAt,
        SubjectPrice = subjectPrice,
        BenchmarkPrice = StampedBenchmark,
    };

    private async Task<ThesisEvent> SeedAsync(ThesisEvent thesisEvent)
    {
        await using var db = CreateContext();
        db.ThesisEvents.Add(thesisEvent);
        await db.SaveChangesAsync();
        return thesisEvent;
    }

    private async Task<ThesisEvent> EventAsync(ThesisEvent seeded)
    {
        await using var db = CreateContext();
        return await db.ThesisEvents.IgnoreQueryFilters([OwnerQueryFilter.Name]).AsNoTracking()
            .SingleAsync(e => e.Id == seeded.Id);
    }

    private async Task<bool> BackupExistsAsync()
    {
        await using var db = CreateContext();
        return await db.Database
            .SqlQueryRaw<bool>(
                "SELECT to_regclass('research." + CoinEventRepriceService.BackupTable + "') IS NOT NULL AS \"Value\"")
            .SingleAsync();
    }

    private async Task<List<decimal>> BackedUpSubjectPricesAsync()
    {
        await using var db = CreateContext();
        return await db.Database
            .SqlQueryRaw<decimal>(
                "SELECT \"SubjectPrice\" AS \"Value\" FROM research." + CoinEventRepriceService.BackupTable)
            .ToListAsync();
    }

    private sealed class DecemberCloses : IMarketDataService
    {
        private static readonly Dictionary<string, IReadOnlyList<DailyClose>> Closes = new()
        {
            ["ETH-USD"] =
            [
                new(new DateOnly(2026, 12, 14), PairAtMidnight),
                new(new DateOnly(2026, 12, 15), 1379.5851m),
                new(new DateOnly(2026, 12, 16), 1358.8394m),
            ],
            ["ETH"] =
            [
                new(new DateOnly(2026, 12, 14), FundStamp),
                new(new DateOnly(2026, 12, 15), 13.38m),
                new(new DateOnly(2026, 12, 16), 12.91m),
            ],
            ["SPY"] =
            [
                new(new DateOnly(2026, 12, 14), StampedBenchmark),
                new(new DateOnly(2026, 12, 15), 688.57m),
                new(new DateOnly(2026, 12, 16), 696.15m),
            ],
        };

        public Task<IReadOnlyDictionary<string, QuoteCacheEntry>> GetQuotesAsync(
            IReadOnlyCollection<string> tickers, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyDictionary<string, QuoteCacheEntry>>(new Dictionary<string, QuoteCacheEntry>());

        public Task<IReadOnlyList<DailyClose>> GetDailyClosesAsync(
            string ticker, DateOnly since, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<DailyClose>>(
                Closes.TryGetValue(ticker, out var closes) ? closes.Where(c => c.Date >= since).ToList() : []);
    }
}
