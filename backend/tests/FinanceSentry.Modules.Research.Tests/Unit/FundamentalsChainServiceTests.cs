namespace FinanceSentry.Modules.Research.Tests.Unit;

using FinanceSentry.Core.Auth;
using FinanceSentry.Modules.Research.Application.Services.Fundamentals;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Fundamentals;
using FinanceSentry.Modules.Research.Domain.Ports;
using FinanceSentry.Modules.Research.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

/// <summary>
/// #837: the ordered provider chain's rules, over scripted sources — per-basis fill from the first
/// fresh source, freshness fall-through, a failure halting the fall-through, configurable order, and
/// the explicit coverage answer in place of a bare empty list. A rolling-window source's earlier periods are
/// kept in the real <see cref="FundamentalsHistoryStore"/> over an in-memory database.
/// </summary>
public sealed class FundamentalsChainServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 7, 0, 0, 0, TimeSpan.Zero);

    private static readonly DateOnly RecentQuarter = new(2026, 6, 30);
    private static readonly DateOnly RecentYear = new(2025, 12, 31);
    private static readonly DateOnly OldQuarter = new(2023, 6, 30);
    private static readonly DateOnly OldYear = new(2022, 12, 31);

    [Fact]
    public async Task FirstSourceCoveringBothBases_IsTheOnlyOneAsked()
    {
        var first = new ScriptedSource("first", Facts("first", Quarter(RecentQuarter), Year(RecentYear)));
        var second = new ScriptedSource("second", Facts("second", Quarter(RecentQuarter)));

        var result = await Chain([first, second]).GetFundamentalsAsync("AAPL", 20);

        second.Calls.Should().Be(0);
        result.Facts.Should().OnlyContain(f => f.SourceProvenance!.Provider == "first");
        result.Coverage.Status.Should().Be(FundamentalsCoverageStatus.Covered);
        result.Coverage.Reason.Should().BeNull();
        result.Coverage.Bases.Should().BeEquivalentTo(
        [
            new FundamentalsBasisCoverage(FundamentalsBasis.Quarterly, "first", RecentQuarter, false),
            new FundamentalsBasisCoverage(FundamentalsBasis.Annual, "first", RecentYear, false),
        ]);
    }

    [Fact]
    public async Task MissingBasis_IsFilledWholeByTheNextSource_NeverMixedWithinABasis()
    {
        // GRAB's shape: EDGAR has fiscal years only; the quarters come from the next source.
        var edgar = new ScriptedSource("edgar", Facts("edgar", Year(RecentYear), Year(new DateOnly(2024, 12, 31))));
        var yahoo = new ScriptedSource("yahoo", Facts("yahoo",
            Quarter(RecentQuarter), Quarter(new DateOnly(2026, 3, 31)), Year(RecentYear)));

        var result = await Chain([edgar, yahoo]).GetFundamentalsAsync("GRAB", 20);

        result.Facts.Where(f => f.FiscalPeriod == "FY").Should().OnlyContain(f => f.SourceProvenance!.Provider == "edgar");
        result.Facts.Where(f => f.FiscalPeriod != "FY").Should().OnlyContain(f => f.SourceProvenance!.Provider == "yahoo");
        result.Facts.Should().HaveCount(4, "yahoo's own annual row is not used: edgar already supplies the annual basis");
        result.Coverage.Bases.Select(b => (b.Basis, b.Provider)).Should().BeEquivalentTo(
            [(FundamentalsBasis.Quarterly, "yahoo"), (FundamentalsBasis.Annual, "edgar")]);
    }

    [Fact]
    public async Task StaleSeries_FallsThroughToAFresherSource()
    {
        // A filer that moved from us-gaap 10-Ks to IFRS 20-Fs: old us-gaap history must not hide the IFRS years.
        var usGaap = new ScriptedSource("us-gaap", Facts("us-gaap", Quarter(OldQuarter), Year(OldYear)));
        var ifrs = new ScriptedSource("ifrs", Facts("ifrs", Year(RecentYear)));

        var result = await Chain([usGaap, ifrs]).GetFundamentalsAsync("XYZ", 20);

        result.Coverage.Bases.Should().ContainEquivalentOf(
            new FundamentalsBasisCoverage(FundamentalsBasis.Annual, "ifrs", RecentYear, false));
        // Nobody has fresh quarters, so the stale ones are kept — and flagged.
        result.Coverage.Bases.Should().ContainEquivalentOf(
            new FundamentalsBasisCoverage(FundamentalsBasis.Quarterly, "us-gaap", OldQuarter, true));
    }

    [Fact]
    public async Task FailedSource_HaltsTheFallThrough()
    {
        var edgar = new ScriptedSource("edgar", FundamentalsSourceResult.Failed("503 from data.sec.gov"));
        var yahoo = new ScriptedSource("yahoo", Facts("yahoo", Quarter(RecentQuarter), Year(RecentYear)));

        var result = await Chain([edgar, yahoo]).GetFundamentalsAsync("AAPL", 20);

        yahoo.Calls.Should().Be(0, "an outage must not swap in another provider's series for this run");
        result.Facts.Should().BeEmpty();
        result.Coverage.Status.Should().Be(FundamentalsCoverageStatus.SourceUnavailable);
        result.Coverage.Reason.Should().Contain("edgar unavailable").And.Contain("503");
    }

    [Fact]
    public async Task FailedSourceWithAnErrorCode_CarriesItOnTheCoverage()
    {
        // #1375: a caller can tell "the ticker->CIK map is down" from a generic provider failure.
        var edgar = new ScriptedSource("edgar", FundamentalsSourceResult.Failed(
            "EDGAR ticker->CIK map unavailable", errorCode: EdgarErrorCodes.MapUnavailable));

        var result = await Chain([edgar]).GetFundamentalsAsync("MU", 20);

        result.Coverage.Status.Should().Be(FundamentalsCoverageStatus.SourceUnavailable);
        result.Coverage.ErrorCode.Should().Be(EdgarErrorCodes.MapUnavailable);
    }

    [Fact]
    public async Task FailedSourceWithoutAnErrorCode_LeavesTheCoverageCodeNull()
    {
        var edgar = new ScriptedSource("edgar", FundamentalsSourceResult.Failed("503 from data.sec.gov"));

        var result = await Chain([edgar]).GetFundamentalsAsync("MU", 20);

        result.Coverage.ErrorCode.Should().BeNull();
    }

    [Fact]
    public async Task FailureAfterAPartialAnswer_KeepsWhatWasSupplied_AndSaysWhatIsMissing()
    {
        var edgar = new ScriptedSource("edgar", Facts("edgar", Year(RecentYear)));
        var yahoo = new ScriptedSource("yahoo", FundamentalsSourceResult.Failed("429"));

        var result = await Chain([edgar, yahoo]).GetFundamentalsAsync("GRAB", 20);

        result.Coverage.Status.Should().Be(FundamentalsCoverageStatus.Covered);
        result.Coverage.Reason.Should().Contain("no source has quarterly periods").And.Contain("yahoo unavailable");
        result.Facts.Should().ContainSingle();
    }

    [Fact]
    public async Task ThrowingSource_IsTreatedAsFailed()
    {
        var broken = new ScriptedSource("broken", () => throw new HttpRequestException("socket closed"));

        var result = await Chain([broken]).GetFundamentalsAsync("AAPL", 20);

        result.Coverage.Status.Should().Be(FundamentalsCoverageStatus.SourceUnavailable);
    }

    [Fact]
    public async Task NoSourceHasAnything_ReturnsTheExplicitFlag_NotABareEmptyList()
    {
        var edgar = new ScriptedSource("edgar", FundamentalsSourceResult.NoData(
            "not in the SEC ticker map", FundamentalsIssuerType.NotSecRegistrant));
        var yahoo = new ScriptedSource("yahoo", FundamentalsSourceResult.NoData("no fundamentals timeseries"));

        var result = await Chain([edgar, yahoo]).GetFundamentalsAsync("EVVTY", 20);

        result.Facts.Should().BeEmpty();
        result.Coverage.Status.Should().Be(FundamentalsCoverageStatus.NoSourceAvailable);
        result.Coverage.IssuerType.Should().Be(FundamentalsIssuerType.NotSecRegistrant);
        result.Coverage.Reason.Should().Contain("edgar: not in the SEC ticker map").And.Contain("yahoo: no fundamentals timeseries");
    }

    [Fact]
    public async Task InvestmentFund_IsAnUnsupportedIssuerType()
    {
        var edgar = new ScriptedSource("edgar", FundamentalsSourceResult.NoData(
            "no us-gaap facts filed", FundamentalsIssuerType.InvestmentFund));

        var result = await Chain([edgar]).GetFundamentalsAsync("TLT", 20);

        result.Coverage.Status.Should().Be(FundamentalsCoverageStatus.UnsupportedIssuerType);
        result.Coverage.IssuerType.Should().Be(FundamentalsIssuerType.InvestmentFund);
    }

    [Fact]
    public async Task InvestmentFund_StaysUnsupported_WhenALaterSourceFails()
    {
        var edgar = new ScriptedSource("edgar", FundamentalsSourceResult.NoData(
            "no us-gaap facts filed", FundamentalsIssuerType.InvestmentFund));
        var yahoo = new ScriptedSource("yahoo", FundamentalsSourceResult.Failed("429"));

        var result = await Chain([edgar, yahoo]).GetFundamentalsAsync("TLT", 20);

        result.Coverage.Status.Should().Be(FundamentalsCoverageStatus.UnsupportedIssuerType);
        result.Coverage.IssuerType.Should().Be(FundamentalsIssuerType.InvestmentFund);
    }

    [Fact]
    public async Task ConfiguredOrder_DecidesWhoIsAskedFirst_AndLeavesOutUnlistedSources()
    {
        var a = new ScriptedSource("a", Facts("a", Quarter(RecentQuarter), Year(RecentYear)));
        var b = new ScriptedSource("b", Facts("b", Quarter(RecentQuarter), Year(RecentYear)));
        var c = new ScriptedSource("c", Facts("c", Quarter(RecentQuarter), Year(RecentYear)));

        var result = await Chain([a, b, c], order: ["b", "nope", "a"]).GetFundamentalsAsync("AAPL", 20);

        result.Facts.Should().OnlyContain(f => f.SourceProvenance!.Provider == "b");
        a.Calls.Should().Be(0);
        c.Calls.Should().Be(0);
    }

    [Fact]
    public void DefaultOrder_IsEdgarUsGaap_ThenIfrs_ThenYahoo()
        => FundamentalsOptions.DefaultSourceOrder.Should().Equal(
            FundamentalsSourceNames.SecEdgarUsGaap, FundamentalsSourceNames.SecEdgarIfrs, FundamentalsSourceNames.YahooFinance);

    [Fact]
    public async Task RollingWindowSource_RestatedPeriod_IsServedAtItsRestatedValue_AfterTheWindowDropsIt()
    {
        // Each period a rolling-window source serves is kept as it last arrived: a quarter it restated reads back
        // at the restated value once the source stops serving it.
        var history = InMemoryFundamentalsHistory.Create(new FixedTimeProvider(Now));
        var q2 = new DateOnly(2025, 6, 30);
        var q3 = new DateOnly(2025, 9, 30);
        var q4 = new DateOnly(2025, 12, 31);
        var firstRead = Now.AddDays(-180);
        var restatingRead = Now.AddDays(-90);

        await Read(history, firstRead, (q2, 100m), (q3, 110m));
        await Read(history, restatingRead, (q2, 105m), (q3, 110m), (q4, 120m));
        var result = await Read(history, Now, (q3, 110m), (q4, 120m), (RecentQuarter, 130m));

        result.Facts.Select(f => f.PeriodEnd).Should().Equal(RecentQuarter, q4, q3, q2);
        var kept = result.Facts.Single(f => f.PeriodEnd == q2);
        kept.Value.Should().Be(105m);
        kept.SourceProvenance.Should().Be(new SourceProvenance("yahoo", null, restatingRead));
    }

    [Fact]
    public async Task RollingWindowSource_WhenTheStoreIsUnreachable_ServesItsLiveAnswer_AndSaysTheEarlierPeriodsAreMissing()
    {
        // #1625: a failure reaches its reader. A database that refuses the connection leaves the live quarters
        // standing, and the coverage names what is missing, so a trigger that needed the earlier periods is not
        // read as a provider outage or as no data.
        var services = new ServiceCollection();
        services.AddSingleton<ICurrentUser>(new FixedCurrentUser(null));
        services.AddDbContext<ResearchDbContext>(o => o.UseNpgsql(
            "Host=127.0.0.1;Port=1;Database=research;Username=research;Password=research;Timeout=2"));
        var unreachable = new FundamentalsHistoryStore(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), new FixedTimeProvider(Now));
        var yahoo = new ScriptedSource("yahoo", Facts("yahoo", Quarter(RecentQuarter), Quarter(new DateOnly(2026, 3, 31))), rollingWindow: true);

        var result = await Chain([yahoo], history: unreachable).GetFundamentalsAsync("GRAB", 20);

        result.Facts.Select(f => f.PeriodEnd).Should().Equal(RecentQuarter, new DateOnly(2026, 3, 31));
        result.Coverage.Status.Should().Be(FundamentalsCoverageStatus.Covered);
        result.Coverage.Reason.Should().Contain("yahoo periods kept from earlier reads are unavailable");
    }

    [Fact]
    public async Task RollingWindowSource_LineItStoppedServing_IsNotRevivedFromKeptPeriods()
    {
        // A kept period only extends a line the source still serves. A line it served earlier and now omits (GRAB's
        // diluted EPS between October and December 2026) stays absent, so no reader takes the old quarters for the newest.
        var history = InMemoryFundamentalsHistory.Create(new FixedTimeProvider(Now));
        var q3 = new DateOnly(2025, 9, 30);
        var firstRead = Now.AddDays(-60);

        FundamentalFact Fact(string concept, DateOnly end, DateTimeOffset readAt) => new(
            "GRAB", concept, concept, "USD", 1m, end, "3M", null, string.Empty, "test", new SourceProvenance("yahoo", null, readAt));
        async Task<FundamentalsResult> ReadAt(DateTimeOffset readAt, params FundamentalFact[] served)
            => await Chain([new ScriptedSource("yahoo", FundamentalsSourceResult.WithFacts(served.ToList()), rollingWindow: true)],
                history: history, now: readAt).GetFundamentalsAsync("GRAB", 20);

        await ReadAt(firstRead, Fact("Revenue", q3, firstRead), Fact("DilutedEps", q3, firstRead));
        var result = await ReadAt(Now, Fact("Revenue", RecentQuarter, Now));

        result.Facts.Should().NotContain(f => f.Concept == "DilutedEps");
    }

    [Fact]
    public async Task Facts_AreTrimmedPerConcept_NewestFirst()
    {
        var source = new ScriptedSource("s", Facts("s",
            Quarter(RecentQuarter), Quarter(new DateOnly(2026, 3, 31)), Quarter(new DateOnly(2025, 12, 31)), Year(RecentYear)));

        var result = await Chain([source]).GetFundamentalsAsync("AAPL", 2);

        result.Facts.Select(f => f.PeriodEnd).Should().Equal(RecentQuarter, new DateOnly(2026, 3, 31));
    }

    private static FundamentalsChainService Chain(
        IEnumerable<IFundamentalsSource> sources,
        string[]? order = null,
        IFundamentalsHistoryStore? history = null,
        DateTimeOffset? now = null)
    {
        var list = sources.ToList();
        var options = new FundamentalsOptions { SourceOrder = order ?? list.Select(s => s.Name).ToArray() };
        var clock = new FixedTimeProvider(now ?? Now);
        return new FundamentalsChainService(
            list, history ?? InMemoryFundamentalsHistory.Create(clock), Options.Create(options), clock, NullLogger<FundamentalsChainService>.Instance);
    }

    // One read of a rolling-window source serving these Revenue quarters at readAt, through a chain of its own (as
    // separate runs read it), over the shared history.
    private static Task<FundamentalsResult> Read(
        IFundamentalsHistoryStore history, DateTimeOffset readAt, params (DateOnly End, decimal Value)[] quarters)
    {
        var served = FundamentalsSourceResult.WithFacts(quarters
            .Select(q => new FundamentalFact(
                "GRAB", "Revenue", "OperatingRevenue", "USD", q.Value, q.End, "3M", null, string.Empty, "test",
                new SourceProvenance("yahoo", null, readAt)))
            .ToList());
        return Chain([new ScriptedSource("yahoo", served, rollingWindow: true)], history: history, now: readAt)
            .GetFundamentalsAsync("GRAB", 20);
    }

    private static (DateOnly End, string Period) Quarter(DateOnly end) => (end, "3M");

    private static (DateOnly End, string Period) Year(DateOnly end) => (end, "FY");

    private static FundamentalsSourceResult Facts(string provider, params (DateOnly End, string Period)[] periods)
        => FundamentalsSourceResult.WithFacts(periods
            .Select(p => new FundamentalFact(
                "T", "Revenue", "Revenue", "USD", 100m, p.End, p.Period, null, string.Empty, "test",
                new SourceProvenance(provider, null, Now)))
            .ToList());

    private sealed class ScriptedSource(string name, Func<FundamentalsSourceResult> answer, bool rollingWindow = false)
        : IFundamentalsSource
    {
        public ScriptedSource(string name, FundamentalsSourceResult result, bool rollingWindow = false)
            : this(name, () => result, rollingWindow)
        {
        }

        public int Calls { get; private set; }

        public string Name => name;

        public bool ServesRollingWindow => rollingWindow;

        public Task<FundamentalsSourceResult> FetchAsync(string ticker, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(answer());
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
