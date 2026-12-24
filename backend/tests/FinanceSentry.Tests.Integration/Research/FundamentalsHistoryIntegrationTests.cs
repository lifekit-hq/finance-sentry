namespace FinanceSentry.Tests.Integration.Research;

using FinanceSentry.Modules.Research.Application.Services.Fundamentals;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;
using FinanceSentry.Modules.Research.Infrastructure.Persistence;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static FinanceSentry.Tests.Integration.Research.FundamentalsChainHarness;

/// <summary>
/// Yahoo serves a foreign private issuer's last five quarters only, and a two-quarter year-over-year reading needs
/// six. GRAB was read twice, in October 2026 (quarters ending 2025-06-30 to 2026-06-30) and in December 2026, after its
/// next report (2025-09-30 to 2026-09-30). Each test reads the October answer in one process, as the daily monitor
/// run would, then the December answer in another, over one Postgres 14 database (the production major).
/// </summary>
[Trait("Category", "Integration")]
public sealed class FundamentalsHistoryIntegrationTests
{
    private static readonly DateOnly OctoberOnlyQuarter = new(2025, 6, 30);

    [DockerRequiredFact]
    public async Task Grab_QuarterYahooDroppedSinceOctober_IsServedFromTheOctoberRead_BesideDecembersLiveFive()
    {
        await using var database = await PostgresServer.Postgres14.CreateDatabaseAsync();
        await CreateSchemaAsync(database);

        await new FundamentalsChainHarness()
            .BuildChain(OctoberCapture, OctoberYahoo, o => o.UseNpgsql(database.ConnectionString))
            .GetFundamentalsAsync("GRAB", 20);
        var december = await new FundamentalsChainHarness()
            .BuildChain(DecemberCapture, DecemberYahoo, o => o.UseNpgsql(database.ConnectionString))
            .GetFundamentalsAsync("GRAB", 20);

        var quarters = december.Facts.Where(f => f.Concept == "Revenue" && f.FiscalPeriod == "3M").ToList();
        quarters.Select(f => f.PeriodEnd).Should().Equal(
            new DateOnly(2026, 9, 30),
            new DateOnly(2026, 6, 30),
            new DateOnly(2026, 3, 31),
            new DateOnly(2025, 12, 31),
            new DateOnly(2025, 9, 30),
            OctoberOnlyQuarter);
        var kept = quarters.Single(f => f.PeriodEnd == OctoberOnlyQuarter);
        kept.Value.Should().Be(819_000_000m);
        kept.Label.Should().Be("TotalRevenue", "October's Yahoo answer still carried the TotalRevenue series");
        kept.SourceProvenance!.Provider.Should().Be(FundamentalsSourceNames.YahooFinance);
        kept.SourceProvenance.IngestedAt.Should().Be(OctoberCapture);
        quarters.Where(f => f.PeriodEnd != OctoberOnlyQuarter)
            .Should().OnlyContain(f => f.SourceProvenance!.IngestedAt == DecemberCapture);

        // Yahoo's own years are kept too, yet the annual basis stays wholly EDGAR's.
        december.Facts.Where(f => f.FiscalPeriod == "FY")
            .Should().OnlyContain(f => f.SourceProvenance!.Provider == FundamentalsSourceNames.SecEdgarIfrs);
    }

    [DockerRequiredFact]
    public async Task ThesisMonitor_EvaluatesGrabsTwoQuarterRevenueYoy_OnceYahooHasServedSixQuartersAcrossReads()
    {
        await using var database = await PostgresServer.Postgres14.CreateDatabaseAsync();
        await CreateSchemaAsync(database);
        await new FundamentalsChainHarness()
            .BuildChain(OctoberCapture, OctoberYahoo, o => o.UseNpgsql(database.ConnectionString))
            .GetFundamentalsAsync("GRAB", 20);

        // A threshold both quarters sit under, so the evaluation shows its readings as a break.
        var growth = new ThesisInvalidationTrigger(ThesisMetric.RevenueYoy, "lessThan", 0.30m, ConsecutivePeriods: 2);
        var grab = Thesis("GRAB", growth);
        var summary = await RunMonitorAsync(
            new FundamentalsChainHarness().BuildChain(
                DecemberCapture, DecemberYahoo, o => o.UseNpgsql(database.ConnectionString)),
            grab);

        summary.Unmonitorable.Should().BeEmpty();
        summary.BreaksRaised.Should().Be(1);
        // 2026-09-30 against 2025-09-30: (1,112M - 873M) / 873M; 2026-06-30 against the kept 2025-06-30:
        // (998M - 819M) / 819M.
        grab.BrokenReason.Should().Contain("observed [0.2738, 0.2186]");
    }

    [DockerRequiredFact]
    public async Task ThesisMonitor_ReadsGrabsDilutedEpsAsNotReported_ThoughTheOctoberReadServedIt()
    {
        // Yahoo served GRAB's diluted EPS quarters in October and none in December. A kept period only extends a line
        // the source still serves, so the trigger reads concept_not_reported instead of taking October's quarters for
        // the newest.
        await using var database = await PostgresServer.Postgres14.CreateDatabaseAsync();
        await CreateSchemaAsync(database);
        await new FundamentalsChainHarness()
            .BuildChain(OctoberCapture, OctoberYahoo, o => o.UseNpgsql(database.ConnectionString))
            .GetFundamentalsAsync("GRAB", 20);

        var eps = new ThesisInvalidationTrigger(ThesisMetric.DilutedEps, "lessThan", 0m);
        var summary = await RunMonitorAsync(
            new FundamentalsChainHarness().BuildChain(
                DecemberCapture, DecemberYahoo, o => o.UseNpgsql(database.ConnectionString)),
            Thesis("GRAB", eps));

        summary.Unmonitorable.Should().ContainSingle().Which.Triggers.Should().ContainSingle(t =>
            t.Metric == ThesisMetric.DilutedEps && t.Reason == NonEvaluableReason.ConceptNotReported);
    }

    // Research's migrations cannot run alone on a new database (its M012 needs Risk's schema), so the schema comes
    // from the model; ModelSnapshotSyncTests holds the migrations to that model.
    private static async Task CreateSchemaAsync(TestDatabase database)
    {
        await using var db = new ResearchDbContext(
            new DbContextOptionsBuilder<ResearchDbContext>().UseNpgsql(database.ConnectionString).Options,
            new FixedCurrentUser(null));
        await db.Database.EnsureCreatedAsync();
    }
}
