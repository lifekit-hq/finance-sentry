namespace FinanceSentry.Tests.Integration.Research;

using FinanceSentry.Modules.Research.Application.Commands;
using FinanceSentry.Modules.Research.Application.Queries;
using FinanceSentry.Modules.Research.Application.Services.Fundamentals;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Fundamentals;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;
using FluentAssertions;
using Xunit;
using static FinanceSentry.Tests.Integration.Research.FundamentalsChainHarness;

/// <summary>
/// #837 acceptance, end to end through the module's real registration (<see cref="FundamentalsChainHarness"/>),
/// on the responses recorded 2026-10-07. Covers (a) a domestic filer unchanged, (b) a foreign private issuer
/// resolved via fallback, (c) a ticker no source covers, and the thesis monitor on both.
/// </summary>
public sealed class FundamentalsChainIntegrationTests
{
    private readonly FundamentalsChainHarness harness = new();

    [Fact]
    public async Task DomesticFiler_IsServedByEdgarUsGaapAlone_Unchanged()
    {
        var handler = new GetFundamentalsQueryHandler(harness.BuildChain());

        var result = await handler.Handle(new GetFundamentalsQuery("DUOL", 20), CancellationToken.None);

        result.Coverage.Status.Should().Be(FundamentalsCoverageStatus.Covered);
        result.Coverage.IssuerType.Should().Be(FundamentalsIssuerType.DomesticFiler);
        result.Coverage.Bases.Should().OnlyContain(b => b.Provider == FundamentalsSourceNames.SecEdgarUsGaap && !b.Stale);
        result.Facts.Should().NotBeEmpty();
        result.Facts.Should().OnlyContain(f => f.Taxonomy == FundamentalFact.UsGaapTaxonomy
            && f.SourceProvenance!.Provider == FundamentalsSourceNames.SecEdgarUsGaap);
        harness.Requests.Should().NotContain(u => u.AbsolutePath.Contains("/ifrs-full/", StringComparison.Ordinal),
            "a filer EDGAR us-gaap covers fresh on both bases never reaches another source");
        harness.Requests.Should().NotContain(u => u.Host.EndsWith("yahoo.com", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ForeignPrivateIssuer_Grab_IsResolvedViaTheChain_WithProvenanceOnEveryFact()
    {
        var handler = new GetFundamentalsQueryHandler(harness.BuildChain());

        var result = await handler.Handle(new GetFundamentalsQuery("GRAB", 8), CancellationToken.None);

        result.Coverage.Status.Should().Be(FundamentalsCoverageStatus.Covered);
        result.Coverage.IssuerType.Should().Be(FundamentalsIssuerType.ForeignPrivateIssuer);
        result.Coverage.Bases.Select(b => (b.Basis, b.Provider)).Should().BeEquivalentTo(
        [
            (FundamentalsBasis.Quarterly, FundamentalsSourceNames.YahooFinance),
            (FundamentalsBasis.Annual, FundamentalsSourceNames.SecEdgarIfrs),
        ]);

        // >= 4 recent periods of Revenue and OperatingIncome, every one with provenance.
        foreach (var concept in new[] { "Revenue", "OperatingIncome" })
        {
            var series = result.Facts.Where(f => f.Concept == concept).ToList();
            series.Should().HaveCountGreaterThanOrEqualTo(4);
            series.Where(f => f.FiscalPeriod == "3M").Should().HaveCount(5);
            series.Max(f => f.PeriodEnd).Should().Be(new DateOnly(2026, 6, 30));
        }

        result.Facts.Should().OnlyContain(f => f.SourceProvenance != null && f.SourceProvenance.DocumentUrl != null);
        result.Facts.Where(f => f.FiscalPeriod == "FY").Should().OnlyContain(f =>
            f.SourceProvenance!.Provider == FundamentalsSourceNames.SecEdgarIfrs && f.Form == "20-F");
        result.Facts.Where(f => f.FiscalPeriod != "FY").Should().OnlyContain(f =>
            f.SourceProvenance!.Provider == FundamentalsSourceNames.YahooFinance);
    }

    [Fact]
    public async Task UncoveredTicker_ReturnsTheExplicitFlag_NotABareEmptyList()
    {
        var handler = new GetFundamentalsQueryHandler(harness.BuildChain());

        var result = await handler.Handle(new GetFundamentalsQuery("NOSUCHTKR", 5), CancellationToken.None);

        result.Facts.Should().BeEmpty();
        result.Coverage.Status.Should().Be(FundamentalsCoverageStatus.NoSourceAvailable);
        result.Coverage.IssuerType.Should().Be(FundamentalsIssuerType.NotSecRegistrant);
        result.Coverage.Reason.Should().Contain(FundamentalsSourceNames.SecEdgarUsGaap)
            .And.Contain(FundamentalsSourceNames.YahooFinance);
    }

    [Fact]
    public async Task ThesisMonitor_EvaluatesGrabOnTheChainsQuarters_AndNamesWhatItCannotSee()
    {
        // GRAB's thesis triggers: operating margin reversing to a loss, and revenue YoY under 10%,
        // each for two consecutive quarters.
        var margin = new ThesisInvalidationTrigger(ThesisMetric.OperatingMargin, "lessThan", 0m, ConsecutivePeriods: 2);
        var growth = new ThesisInvalidationTrigger(ThesisMetric.RevenueYoy, "lessThan", 0.10m, ConsecutivePeriods: 2);
        var grab = Thesis("GRAB", margin, growth);
        var uncovered = Thesis("NOSUCHTKR", margin);

        var summary = await RunMonitorAsync(harness.BuildChain(), grab, uncovered);

        // Operating margin is evaluated on Yahoo's five quarters (positive both times: held, no break);
        // a two-quarter revenue YoY needs six, so it is reported blind with the coverage behind it.
        summary.BreaksRaised.Should().Be(0);
        var grabBlind = summary.Unmonitorable.Single(u => u.ThesisId == grab.Id);
        grabBlind.Status.Should().Be(ThesisMonitorability.PartiallyMonitorable);
        grabBlind.Triggers.Should().ContainSingle().Which.Should().Match<UnmonitorableTrigger>(t =>
            t.Metric == ThesisMetric.RevenueYoy
            && t.Reason == NonEvaluableReason.InsufficientPeriods
            && t.Coverage!.Bases.Any(b => b.Basis == FundamentalsBasis.Quarterly && b.Provider == FundamentalsSourceNames.YahooFinance));

        var uncoveredBlind = summary.Unmonitorable.Single(u => u.ThesisId == uncovered.Id);
        uncoveredBlind.Status.Should().Be(ThesisMonitorability.Unmonitorable);
        uncoveredBlind.Triggers.Single().Coverage!.Status.Should().Be(FundamentalsCoverageStatus.NoSourceAvailable);
    }
}
