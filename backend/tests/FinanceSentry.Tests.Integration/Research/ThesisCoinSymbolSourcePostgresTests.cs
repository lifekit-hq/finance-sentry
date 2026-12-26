namespace FinanceSentry.Tests.Integration.Research;

using FinanceSentry.Core.Auditing;
using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Services;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Commands;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Application.Services.Fundamentals;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Revisions;
using FinanceSentry.Modules.Research.Infrastructure.Persistence;
using FinanceSentry.Modules.Research.Infrastructure.Persistence.Repositories;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

/// <summary>
/// Goal: a thesis on a coin no crypto venue of the owner ever recorded reads its price under the coin's dollar pair.
/// The owner records it on the thesis, and the theses' coin source names it to every price reader: a live thesis
/// speaks for its ticker, and a closed one keeps speaking through its journal, because confirming a close deletes the
/// thesis before its Closed event is stamped. Goal: the CRYPTO umbrella thesis is priced on the measure the owner
/// chose for it (BITW), a price stand-in the same source names. The prices are the Yahoo chart endpoint's readings of
/// 24-26 December 2026: LINK is Interlink Electronics (an equity) at 3.735, LINK-USD is Chainlink at 7.835, BITW is
/// the Bitwise 10 Crypto Index Fund at 32.29, CRYPTO has no quote, SPY closed at 740.23.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ThesisCoinSymbolSourcePostgresTests : IAsyncLifetime
{
    private const decimal InterlinkElectronics = 3.735m;
    private const decimal ChainlinkPair = 7.835m;
    private const decimal BitwiseTenCryptoIndexFund = 32.29m;
    private const decimal Spy = 740.23m;

    private static readonly ThesisInvalidationTrigger Drawdown = new("price_drawdown", "greaterThan", 0.30m);

    private readonly Guid _owner = Guid.NewGuid();
    private readonly Guid _someoneElse = Guid.NewGuid();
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

    [DockerRequiredFact]
    public async Task A_coin_thesis_no_venue_recorded_is_stamped_at_its_dollar_pair_when_saved_and_when_closed()
    {
        var saved = await SaveAsync("LINK", subjectIsCoin: true);
        var close = await SeedCloseProposalAsync(saved);

        await ConfirmAsync(close);

        var events = await EventsAsync(saved.Id);
        events.Select(e => e.EventType).Should().Equal(ThesisEventType.Created, ThesisEventType.Closed);
        events.Should().AllSatisfy(e =>
        {
            e.SubjectPrice.Should().Be(ChainlinkPair, "LINK alone is Interlink Electronics at {0}", InterlinkElectronics);
            e.BenchmarkPrice.Should().Be(Spy);
            e.PricesPending.Should().BeFalse();
        });
    }

    [DockerRequiredFact]
    public async Task Names_the_tickers_live_theses_record_as_coins_and_never_a_listed_security_or_another_persons()
    {
        await SeedAsync(
            Thesis(_owner, "LINK", subjectIsCoin: true),
            Thesis(_owner, "MU", subjectIsCoin: false),
            Thesis(_someoneElse, "ATOM", subjectIsCoin: true));

        var coins = await ReadWithNoOneInScopeAsync();

        coins.Should().BeEquivalentTo(new[] { "LINK" });
    }

    [DockerRequiredFact]
    public async Task A_closed_thesis_keeps_naming_its_coin_through_its_journal_unless_its_last_version_or_a_live_thesis_says_otherwise()
    {
        var closedCoin = Guid.NewGuid();
        var revisedToListed = Guid.NewGuid();
        var closedCoinNowListed = Guid.NewGuid();
        await SeedAsync(
            Audited(closedCoin, "ATOM", ThesisEventType.Created, prior: null, next: Version("ATOM", true)),
            Audited(closedCoin, "ATOM", ThesisEventType.Closed, prior: Version("ATOM", true), next: null, minutesLater: 2),
            Audited(revisedToListed, "AVAX", ThesisEventType.Created, prior: null, next: Version("AVAX", true)),
            Audited(revisedToListed, "AVAX", ThesisEventType.Revised, Version("AVAX", true), Version("AVAX", false), minutesLater: 1),
            Audited(closedCoinNowListed, "LINK", ThesisEventType.Created, prior: null, next: Version("LINK", true)),
            Thesis(_owner, "LINK", subjectIsCoin: false));

        var coins = await ReadWithNoOneInScopeAsync();

        coins.Should().BeEquivalentTo(new[] { "ATOM" });
    }

    [DockerRequiredFact]
    public async Task An_umbrella_thesis_is_stamped_at_its_stand_in_when_saved_and_when_closed()
    {
        var saved = await SaveAsync("CRYPTO", subjectIsCoin: false, priceProxyTicker: "BITW");
        var close = await SeedCloseProposalAsync(saved);

        await ConfirmAsync(close);

        var events = await EventsAsync(saved.Id);
        events.Select(e => e.EventType).Should().Equal(ThesisEventType.Created, ThesisEventType.Closed);
        events.Should().AllSatisfy(e =>
        {
            e.Ticker.Should().Be("CRYPTO");
            e.SubjectPrice.Should().Be(BitwiseTenCryptoIndexFund);
            e.BenchmarkPrice.Should().Be(Spy);
            e.PricesPending.Should().BeFalse();
        });
    }

    [DockerRequiredFact]
    public async Task Names_the_stand_ins_of_the_owners_live_theses_and_of_closed_ones_whose_ticker_no_live_thesis_holds()
    {
        var closedUmbrella = Guid.NewGuid();
        var closedUmbrellaNowPricedAsItself = Guid.NewGuid();
        await SeedAsync(
            Thesis(_owner, "CRYPTO", subjectIsCoin: false, priceProxyTicker: "BITW"),
            Thesis(_owner, "MU", subjectIsCoin: false),
            Thesis(_someoneElse, "DEFI", subjectIsCoin: false, priceProxyTicker: "DEFI-USD"),
            Audited(closedUmbrella, "AI", ThesisEventType.Created, prior: null, next: Version("AI", false, "AIQ")),
            Audited(closedUmbrella, "AI", ThesisEventType.Closed, prior: Version("AI", false, "AIQ"), next: null, minutesLater: 2),
            Audited(closedUmbrellaNowPricedAsItself, "SMH", ThesisEventType.Created, prior: null, next: Version("SMH", false, "SOXX")),
            Thesis(_owner, "SMH", subjectIsCoin: false));

        await using var db = CreateContext();
        var standIns = await new ThesisCoinSymbolSource(db).ReadPriceProxiesAsync(_owner);

        standIns.Should().BeEquivalentTo(new Dictionary<string, string> { ["CRYPTO"] = "BITW", ["AI"] = "AIQ" });
    }

    private ResearchDbContext CreateContext(Guid? actingUser = null) =>
        new(new DbContextOptionsBuilder<ResearchDbContext>().UseNpgsql(_database!.ConnectionString).Options,
            new FixedCurrentUser(actingUser));

    private async Task<IReadOnlySet<string>> ReadWithNoOneInScopeAsync()
    {
        await using var db = CreateContext();
        return await new ThesisCoinSymbolSource(db).ReadAsync(_owner);
    }

    private static ThesisVersion Version(string ticker, bool subjectIsCoin, string? priceProxyTicker = null) =>
        new(ticker, "Case.", null, [], [], [Drawdown], [], subjectIsCoin, priceProxyTicker);

    private static InvestmentThesis Thesis(Guid userId, string ticker, bool subjectIsCoin, string? priceProxyTicker = null) => new()
    {
        UserId = userId,
        Ticker = ticker,
        ThesisText = "Case.",
        InvalidationTriggers = [Drawdown],
        SubjectIsCoin = subjectIsCoin,
        PriceProxyTicker = priceProxyTicker,
    };

    private ThesisEvent Audited(
        Guid thesisId, string ticker, ThesisEventType type, ThesisVersion? prior, ThesisVersion? next, int minutesLater = 0) => new()
        {
            UserId = _owner,
            SubjectType = ThesisSubjectType.Thesis,
            SubjectId = thesisId,
            Ticker = ticker,
            EventType = type,
            Timestamp = new DateTimeOffset(2026, 12, 24, 15, minutesLater, 0, TimeSpan.Zero),
            Audit = new ThesisAudit(prior, next, "Case changed.", null),
        };

    private async Task SeedAsync(params object[] rows)
    {
        await using var seed = CreateContext();
        seed.AddRange(rows);
        await seed.SaveChangesAsync();
    }

    // The owner's save through the real handler, journal and coin reader on Postgres; only the quotes are a stand-in.
    private async Task<ThesisDto> SaveAsync(string ticker, bool subjectIsCoin, string? priceProxyTicker = null)
    {
        await using var ctx = CreateContext(_owner);
        var handler = new SaveThesisCommandHandler(
            new ThesisRepository(ctx), Recorder(ctx), new ResearchWriteScope(ctx),
            new ThesisOriginReader(new ThesisEventRepository(ctx)),
            new LiveThesisTriggerEvaluator(Mock.Of<IFundamentalsService>(), new Quotes()),
            NullLogger<SaveThesisCommandHandler>.Instance);
        return await handler.Handle(
            new SaveThesisCommand(_owner, null, ticker, "Oracle network fees grow with the chains it serves.", [], [], [Drawdown],
                SubjectIsCoin: subjectIsCoin, PriceProxyTicker: priceProxyTicker),
            CancellationToken.None);
    }

    private async Task<ThesisRevision> SeedCloseProposalAsync(ThesisDto thesis)
    {
        var revision = new ThesisRevision
        {
            UserId = _owner,
            Kind = ThesisRevisionKind.Close,
            ProposedBy = ThesisEventOrigin.Ledger,
            SubjectType = ThesisSubjectType.Thesis,
            SubjectId = thesis.Id,
            Ticker = thesis.Ticker,
            Proposed = new ThesisRevisionContent(),
            Rationale = "The fee growth stalled for two quarters.",
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(14),
        };
        await SeedAsync(revision);
        return revision;
    }

    private async Task ConfirmAsync(ThesisRevision revision)
    {
        await using var ctx = CreateContext(_owner);
        var owner = new Mock<IAuditActor>();
        owner.SetupGet(a => a.Kind).Returns(AuditActorKind.OwnerSession);
        await new DecideThesisRevisionCommandHandler(
                new ThesisRevisionRepository(ctx),
                new ThesisRepository(ctx),
                Mock.Of<ICommandHandler<PromoteCandidateCommand, PromoteCandidateResult>>(MockBehavior.Strict),
                Mock.Of<ICommandHandler<SaveThesisCommand, ThesisDto>>(MockBehavior.Strict),
                new DeleteThesisCommandHandler(new ThesisRepository(ctx), new NewsSourceRepository(ctx)),
                Mock.Of<ICommandHandler<DismissThesisBreakCommand, DismissThesisBreakResult>>(MockBehavior.Strict),
                Recorder(ctx),
                owner.Object)
            .Handle(new DecideThesisRevisionCommand(_owner, revision.Id, ThesisRevisionVerdict.Confirm, "Agreed."), default);
    }

    private static ThesisEventRecorder Recorder(ResearchDbContext ctx) => new(
        new ThesisEventRepository(ctx), new Quotes(), new CoinSymbolReader([new ThesisCoinSymbolSource(ctx)]),
        NullLogger<ThesisEventRecorder>.Instance);

    private async Task<List<ThesisEvent>> EventsAsync(Guid thesisId)
    {
        await using var db = CreateContext();
        return await db.ThesisEvents.IgnoreQueryFilters([OwnerQueryFilter.Name]).AsNoTracking()
            .Where(e => e.SubjectId == thesisId)
            .OrderBy(e => e.Timestamp)
            .ToListAsync();
    }

    private sealed class Quotes : IMarketDataService
    {
        private static readonly Dictionary<string, decimal> Prices = new()
        {
            ["LINK"] = InterlinkElectronics,
            ["LINK-USD"] = ChainlinkPair,
            ["BITW"] = BitwiseTenCryptoIndexFund,
            ["SPY"] = Spy,
        };

        public Task<IReadOnlyDictionary<string, QuoteCacheEntry>> GetQuotesAsync(
            IReadOnlyCollection<string> tickers, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyDictionary<string, QuoteCacheEntry>>(tickers
                .Where(Prices.ContainsKey)
                .ToDictionary(t => t, t => new QuoteCacheEntry { Ticker = t, Price = Prices[t] }));

        public Task<IReadOnlyList<DailyClose>> GetDailyClosesAsync(
            string ticker, DateOnly since, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<DailyClose>>([]);
    }
}
