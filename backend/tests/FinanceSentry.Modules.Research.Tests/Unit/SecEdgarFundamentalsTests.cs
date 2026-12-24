namespace FinanceSentry.Modules.Research.Tests.Unit;

using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Application.Services.Fundamentals;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Fundamentals;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

/// <summary>
/// #837: <see cref="SecEdgarService.GetTaxonomyFundamentalsAsync"/> (and the EDGAR half of the
/// provider chain) over recorded EDGAR companyconcept responses (<c>Fixtures/Edgar/</c>, captured
/// 2026-10-07; anything not recorded answers 404, as EDGAR does for a tag the filer never used).
/// GRAB is a foreign private issuer filing IFRS 20-Fs with no us-gaap fundamentals; DUOL is a
/// domestic 10-K/10-Q filer whose chain output is pinned to the snapshot taken before the 20-F path
/// existed.
/// MU, ACN and KR were captured 2026-12-24, when the thesis monitor reported triggers on the first two
/// blind, keeping the facts whose period ends on or after 2023-06-01; KR keeps only the rows filed by
/// 2026-08-31, what EDGAR served before its second-quarter 10-Q. Each is a fiscal calendar the monitor
/// misread: MU (52/53-week year) reports its fourth quarter only inside the 10-K's year, ACN's 10-K lists
/// every quarter under fp FY beside the year, and KR's first quarter runs 16 weeks.
/// DCI, SAM and COFS were captured 2026-12-25 for revenue tagged RevenueFromContractWithCustomerIncludingAssessedTax.
/// DCI moved its revenue from Revenues to that tag after fiscal 2019: Revenues is whole, the including tag and
/// GrossProfit keep the facts whose period ends on or after 2023-06-01. SAM reports net revenue under Revenues and
/// revenue gross of excise taxes under the including tag; both are whole. COFS, a bank, tags its years and first
/// quarters under Revenues and every quarter of one revenue component under the including tag; both are whole.
/// </summary>
public sealed class SecEdgarFundamentalsTests
{
    private const int MaxPerConcept = 20;

    // The day the fixtures were captured: their newest periods are fresh as of this date.
    private static readonly DateTimeOffset CaptureDate = new(2026, 10, 7, 12, 0, 0, TimeSpan.Zero);

    private static readonly string FixtureDir = Path.Combine(AppContext.BaseDirectory, "Unit", "Fixtures", "Edgar");

    private readonly ConcurrentBag<string> requestedPaths = [];

    [Fact]
    public async Task IfrsForeignPrivateIssuer_ReadsIfrsFull20FFacts()
    {
        var sut = CreateFixtureSut();

        var result = await sut.GetTaxonomyFundamentalsAsync("GRAB", FundamentalFact.IfrsTaxonomy);
        var facts = result.Facts;

        result.Outcome.Should().Be(FundamentalsSourceOutcome.Facts);
        result.IssuerType.Should().Be(FundamentalsIssuerType.ForeignPrivateIssuer);
        facts.Should().OnlyContain(f => f.Taxonomy == FundamentalFact.IfrsTaxonomy && f.Form == "20-F");
        facts.Select(f => f.Concept).Distinct().Should().BeEquivalentTo(
            "Revenue", "OperatingIncome", "NetIncome", "DilutedEPS", "StockholdersEquity");

        Fact(facts, "Revenue", new DateOnly(2025, 12, 31)).Value.Should().Be(3_370_000_000m);
        Fact(facts, "NetIncome", new DateOnly(2025, 12, 31)).Value.Should().Be(268_000_000m);
        Fact(facts, "OperatingIncome", new DateOnly(2025, 12, 31)).Value.Should().Be(65_000_000m);
        Fact(facts, "DilutedEPS", new DateOnly(2025, 12, 31)).Unit.Should().Be("USD/shares");
        Fact(facts, "StockholdersEquity", new DateOnly(2025, 12, 31)).Value.Should().Be(6_728_000_000m);
    }

    [Fact]
    public async Task EveryFact_CarriesProvenance_PointingAtItsFiling()
    {
        var sut = CreateFixtureSut();

        var facts = (await sut.GetTaxonomyFundamentalsAsync("GRAB", FundamentalFact.IfrsTaxonomy)).Facts;

        facts.Should().OnlyContain(f => f.SourceProvenance != null
            && f.SourceProvenance.Provider == FundamentalsSourceNames.SecEdgarIfrs
            && f.SourceProvenance.DocumentUrl!.StartsWith("https://www.sec.gov/Archives/edgar/data/1855612/", StringComparison.Ordinal));
        // FY2025 revenue is read from the 20-F filed in 2026 (accession 0001855612-26-000020).
        Fact(facts, "Revenue", new DateOnly(2025, 12, 31)).SourceProvenance!.DocumentUrl.Should().Be(
            "https://www.sec.gov/Archives/edgar/data/1855612/000185561226000020/0001855612-26-000020-index.htm");
    }

    [Fact]
    public async Task Evaluate_IfrsForeignPrivateIssuer_ScoresOnAnnualBasis()
    {
        var sut = CreateFixtureSut();
        var facts = (await sut.GetTaxonomyFundamentalsAsync("GRAB", FundamentalFact.IfrsTaxonomy)).Facts;

        var result = FundamentalsScorer.Evaluate(facts);

        // Before this step the quarterly-only scorer returned a null score for GRAB.
        result.Basis.Should().Be(FundamentalsScorer.AnnualBasis);
        // EPS went -0.03 -> +0.06: growth off a loss base is not evaluable, not -300%.
        result.Score.Should().Be(70);
        result.RevenueYoy.Should().BeApproximately(0.2048623m, 0.0000001m);
        result.EpsYoy.Should().BeNull();
        result.NotEvaluableReasons.Should().Contain("eps_yoy_not_evaluable");
        result.NotEvaluableReasons.Should().Contain("gross_margin_not_evaluable");
    }

    [Fact]
    public async Task IfrsRevenueAndContractRevenueOverlap_KeepsTotalRevenue()
    {
        var sut = CreateFixtureSut();

        var facts = (await sut.GetTaxonomyFundamentalsAsync("GRAB", FundamentalFact.IfrsTaxonomy)).Facts;

        // FY2022: Revenue (total) is 1,433M; RevenueFromContractsWithCustomers is a 52M sub-line.
        Fact(facts, "Revenue", new DateOnly(2022, 12, 31)).Value.Should().Be(1_433_000_000m);
    }

    [Fact]
    public async Task IfrsForeignPrivateIssuer_Skips6KFurnishings()
    {
        var sut = CreateFixtureSut();

        var facts = (await sut.GetTaxonomyFundamentalsAsync("GRAB", FundamentalFact.IfrsTaxonomy)).Facts;

        // The fixtures carry half-year 6-K points (e.g. 2025-06-30); they are not periodic statements.
        facts.Should().NotContain(f => f.PeriodEnd == new DateOnly(2025, 6, 30));
    }

    [Fact]
    public async Task IfrsFilerInUsGaap_IsNoData_NotAFailure()
    {
        var sut = CreateFixtureSut();

        var result = await sut.GetTaxonomyFundamentalsAsync("GRAB", FundamentalFact.UsGaapTaxonomy);

        result.Outcome.Should().Be(FundamentalsSourceOutcome.NoData);
        result.Facts.Should().BeEmpty();
    }

    [Fact]
    public async Task DomesticFiler_ChainOutputUnchangedFromPre20FSnapshot()
    {
        var chain = CreateEdgarChain(CreateFixtureSut());
        var expected = JsonSerializer.Deserialize<List<FactShape>>(
            await File.ReadAllTextAsync(Path.Combine(FixtureDir, "DUOL-fundamentals-pre-20f.json")))!;

        var result = await chain.GetFundamentalsAsync("DUOL", MaxPerConcept);

        result.Facts.Select(FactShape.From).Should().Equal(expected);
        result.Facts.Should().OnlyContain(f => f.Taxonomy == FundamentalFact.UsGaapTaxonomy
            && f.SourceProvenance!.Provider == FundamentalsSourceNames.SecEdgarUsGaap);
        result.Coverage.Status.Should().Be(FundamentalsCoverageStatus.Covered);
        result.Coverage.IssuerType.Should().Be(FundamentalsIssuerType.DomesticFiler);
    }

    [Fact]
    public async Task TenKListingEachQuarterUnderFy_KeepsTheYear_AndReadsItsLastQuarterAsTheFourth()
    {
        var chain = CreateEdgarChain(CreateFixtureSut());

        var facts = (await chain.GetFundamentalsAsync("ACN", MaxPerConcept)).Facts;

        // ACN's 10-K tags the year and the three-month figure ending with it both fp FY. Read by (period end, fp)
        // alone, the quarter replaced the year: FY2026 revenue read 18,679,110,000.
        var revenue = facts.Where(f => f.Concept == "Revenue" && f.PeriodEnd == new DateOnly(2026, 8, 31)).ToList();
        revenue.Should().HaveCount(2);
        revenue.Single(f => f.FiscalPeriod == "FY").Value.Should().Be(74_183_445_000m);
        revenue.Single(f => f.FiscalPeriod == "Q4").Value.Should().Be(18_679_110_000m);
        facts.Single(f => f.Concept == "Revenue" && f.FiscalPeriod == "FY" && f.PeriodEnd == new DateOnly(2025, 8, 31))
            .Value.Should().Be(69_672_977_000m);
    }

    [Fact]
    public async Task MonitorRead_GrossMarginOfAFilerWhoseFourthQuarterIsOnlyInsideThe10KYear_ReadsAdjacentQuarters()
    {
        // MU's fourth quarter of FY2026 is the year less its three 10-Q quarters, for gross profit as for revenue:
        // (107,504 - 7,646 - 17,755 - 35,056) / (133,188 - 13,643 - 23,860 - 41,456) million = 47,047 / 54,229.
        // Without it, the two newest quarters were Q1 FY2027 and Q3 FY2026, 189 days apart: insufficient_periods.
        var trigger = new ThesisInvalidationTrigger(
            ThesisMetric.GrossMargin, ThesisTriggerDirection.LessThan, 0.9m, ConsecutivePeriods: 2);

        var verdict = await MonitorReadAsync(trigger, "MU");

        var breached = verdict.Should().BeOfType<TriggerVerdict.Breached>().Subject;
        breached.Periods.Should().Equal("2027Q1", "2026Q4");
        breached.ObservedValues[0].Should().BeApproximately(55_165m / 63_613m, 0.000001m);
        breached.ObservedValues[1].Should().BeApproximately(47_047m / 54_229m, 0.000001m);
    }

    [Fact]
    public async Task MonitorRead_RevenueYoyOfAFilerWhose10KListsEachQuarterUnderFy_ComparesAdjacentQuarters()
    {
        // Q1 FY2027 on Q1 FY2026: 19,436,395 / 18,742,125 thousand; Q4 FY2026 on Q4 FY2025, both read from the
        // 10-Ks' quarter lists: 18,679,110 / 17,596,260 thousand.
        var trigger = new ThesisInvalidationTrigger(
            ThesisMetric.RevenueYoy, ThesisTriggerDirection.LessThan, 0.1m, ConsecutivePeriods: 2);

        var verdict = await MonitorReadAsync(trigger, "ACN");

        var breached = verdict.Should().BeOfType<TriggerVerdict.Breached>().Subject;
        breached.Periods.Should().Equal("2027Q1", "2026Q4");
        breached.ObservedValues[0].Should().BeApproximately((19_436_395m / 18_742_125m) - 1m, 0.000001m);
        breached.ObservedValues[1].Should().BeApproximately((18_679_110m / 17_596_260m) - 1m, 0.000001m);
    }

    [Fact]
    public async Task MonitorRead_RevenueYoyAcrossASixteenWeekFirstQuarter_ReadsItAdjacentToTheFourth()
    {
        // KR's Q1 2026 (111 days, to 2026-05-23) on Q1 2025: 46,121 / 45,118 million. Q4 FY2025 is the year less
        // its quarters, 147,642 - 45,118 - 33,940 - 33,859 = 34,725, on Q4 FY2024's 147,123 - 45,269 - 33,912
        // - 33,634 = 34,308. The two quarter ends are 112 days apart, which the monitor read as a skipped quarter.
        var trigger = new ThesisInvalidationTrigger(
            ThesisMetric.RevenueYoy, ThesisTriggerDirection.LessThan, 0.05m, ConsecutivePeriods: 2);

        var verdict = await MonitorReadAsync(trigger, "KR");

        var breached = verdict.Should().BeOfType<TriggerVerdict.Breached>().Subject;
        breached.Periods.Should().Equal("2026Q1", "2025Q4");
        breached.ObservedValues[0].Should().BeApproximately((46_121m / 45_118m) - 1m, 0.000001m);
        breached.ObservedValues[1].Should().BeApproximately((34_725m / 34_308m) - 1m, 0.000001m);
    }

    [Fact]
    public async Task DomesticFiler_ChainNeverQueriesIfrsFull()
    {
        var chain = CreateEdgarChain(CreateFixtureSut());

        await chain.GetFundamentalsAsync("DUOL", MaxPerConcept);

        requestedPaths.Should().NotContain(p => p.Contains("/ifrs-full/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FilerThatMovedItsRevenueToTheIncludingAssessedTaxTag_ScoresRevenueGrowthAndGrossMarginOnIt()
    {
        // Source: revenue a filer tags only as RevenueFromContractWithCustomerIncludingAssessedTax was not read, so
        // Donaldson's revenue growth was its fiscal 2019 figure and its gross margin not evaluable.
        // Q1 FY2027 (to 2026-10-31) on Q1 FY2026: 1,028.7 / 935.4 million; gross profit 372.4 of 1,028.7 million.
        var chain = CreateEdgarChain(CreateFixtureSut());

        var facts = (await chain.GetFundamentalsAsync("DCI", FundamentalsScorer.FactsPerConcept)).Facts;
        var result = FundamentalsScorer.Evaluate(facts);

        result.RevenueYoy.Should().BeApproximately((1_028.7m / 935.4m) - 1m, 0.000001m);
        result.GrossMarginLatest.Should().BeApproximately(372.4m / 1_028.7m, 0.000001m);
        result.NotEvaluableReasons.Should().NotContain("revenue_yoy_not_evaluable")
            .And.NotContain("gross_margin_not_evaluable")
            .And.NotContain("gross_margin_trend_not_evaluable");
    }

    // Source: revenue tagged RevenueFromContractWithCustomerIncludingAssessedTax is read only where it is the filer's
    // current revenue, never mixed into the series of another definition.
    // DCI moved its revenue to the including tag after fiscal 2019: Q1 FY2027 is 1,028,700 thousand there.
    // SAM's Revenues are as new and net: Q3 2026 is 520,101 thousand, 555,458 thousand under the including tag.
    // COFS's including tag carries every quarter to 2026-09-30 (5,635 thousand), but its fiscal 2025 there is
    // 18,993 thousand against 227,624 thousand under Revenues, whose newest quarter is Q1 2026 at 59,091 thousand.
    [Theory]
    [InlineData("DCI", "2026-10-31", 1_028_700_000)]
    [InlineData("SAM", "2026-09-26", 520_101_000)]
    [InlineData("COFS", "2026-03-31", 59_091_000)]
    public async Task NewestRevenueQuarter_IsTheIncludingAssessedTaxFigureOnlyWhereItIsTheFilersCurrentRevenue(
        string ticker, string periodEnd, long revenue)
    {
        var sut = CreateFixtureSut();

        var newestQuarter = (await sut.GetTaxonomyFundamentalsAsync(ticker, FundamentalFact.UsGaapTaxonomy)).Facts
            .Where(f => f.Concept == "Revenue" && f.FiscalPeriod != "FY")
            .MaxBy(f => f.PeriodEnd);

        newestQuarter.Should().NotBeNull();
        newestQuarter!.PeriodEnd.Should().Be(DateOnly.Parse(periodEnd, CultureInfo.InvariantCulture));
        newestQuarter.Value.Should().Be(revenue);
    }

    [Fact]
    public async Task UsGaapFactsOn20F_AreKeptAsUsGaap()
    {
        // A foreign private issuer that reports in us-gaap (e.g. BABA) files its annual numbers on 20-F.
        const string revenues = """
            {"label":"Revenues","units":{"USD":[
              {"start":"2024-04-01","end":"2025-03-31","val":137300000000,"accn":"0001104659-25-061815","fy":2025,"fp":"FY","form":"20-F"},
              {"start":"2025-04-01","end":"2025-09-30","val":70000000000,"form":"6-K"}
            ]}}
            """;
        var sut = CreateSut(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            requestedPaths.Add(path);
            if (request.RequestUri.Host == "www.sec.gov")
            {
                return Json(BabaTickerMap);
            }

            return path.EndsWith("/us-gaap/Revenues.json", StringComparison.Ordinal)
                ? Json(revenues)
                : new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var result = await sut.GetTaxonomyFundamentalsAsync("BABA", FundamentalFact.UsGaapTaxonomy);

        result.IssuerType.Should().Be(FundamentalsIssuerType.ForeignPrivateIssuer);
        result.Facts.Should().ContainSingle().Which.Should().Match<FundamentalFact>(f =>
            f.Concept == "Revenue" && f.Form == "20-F" && f.Taxonomy == FundamentalFact.UsGaapTaxonomy
            && f.Value == 137_300_000_000m);
        requestedPaths.Should().NotContain(p => p.Contains("/ifrs-full/", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(FundamentalFact.UsGaapTaxonomy, "Revenues", "CostOfRevenue", "10-K")]
    [InlineData(FundamentalFact.UsGaapTaxonomy, "Revenues", "CostOfGoodsAndServicesSold", "10-K")]
    [InlineData(FundamentalFact.UsGaapTaxonomy, "Revenues", "CostOfGoodsSold", "10-K")]
    [InlineData(FundamentalFact.IfrsTaxonomy, "Revenue", "CostOfSales", "20-F")]
    public async Task FilerWithNoGrossProfitTag_DerivesGrossMargin_FromEachCostOfRevenueTag(
        string taxonomy, string revenueTag, string costTag, string form)
    {
        string Concept(string label, long fy2025, long fy2024) => $$$"""
            {"label":"{{{label}}}","units":{"USD":[
              {"start":"2024-01-01","end":"2024-12-31","val":{{{fy2024}}},"accn":"0000000000-25-000001","fy":2024,"fp":"FY","form":"{{{form}}}"},
              {"start":"2025-01-01","end":"2025-12-31","val":{{{fy2025}}},"accn":"0000000000-26-000001","fy":2025,"fp":"FY","form":"{{{form}}}"}
            ]}}
            """;
        var sut = CreateSut(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.RequestUri.Host == "www.sec.gov")
            {
                return Json(BabaTickerMap);
            }

            if (path.EndsWith($"/{taxonomy}/{revenueTag}.json", StringComparison.Ordinal))
            {
                return Json(Concept("Revenue", 1_000, 800));
            }

            return path.EndsWith($"/{taxonomy}/{costTag}.json", StringComparison.Ordinal)
                ? Json(Concept("Cost", 600, 560))
                : new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var facts = (await sut.GetTaxonomyFundamentalsAsync("BABA", taxonomy)).Facts;

        facts.Select(f => f.Concept).Distinct().Should().BeEquivalentTo("Revenue", "CostOfRevenue");
        var result = FundamentalsScorer.Evaluate(facts);
        result.GrossMarginLatest.Should().Be(0.4m);
        result.GrossMarginTrend.Should().Be(0.1m, "40% in FY2025 against 30% in FY2024");
        result.NotEvaluableReasons.Should().NotContain("gross_margin_not_evaluable");
    }

    [Fact]
    public async Task FilerReportingTotalAndNarrowerCostTags_DerivesGrossMargin_FromTheTotal()
    {
        string Concept(string label, long value) => $$$"""
            {"label":"{{{label}}}","units":{"USD":[
              {"start":"2025-01-01","end":"2025-12-31","val":{{{value}}},"accn":"0000000000-26-000001","fy":2025,"fp":"FY","form":"10-K"}
            ]}}
            """;
        var sut = CreateSut(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.RequestUri.Host == "www.sec.gov")
            {
                return Json(BabaTickerMap);
            }

            if (path.EndsWith("/us-gaap/Revenues.json", StringComparison.Ordinal))
            {
                return Json(Concept("Revenue", 1_000));
            }

            if (path.EndsWith("/us-gaap/CostOfRevenue.json", StringComparison.Ordinal))
            {
                return Json(Concept("Total cost", 700));
            }

            return path.EndsWith("/us-gaap/CostOfGoodsSold.json", StringComparison.Ordinal)
                ? Json(Concept("Product cost", 450))
                : new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var facts = (await sut.GetTaxonomyFundamentalsAsync("BABA", FundamentalFact.UsGaapTaxonomy)).Facts;

        facts.Single(f => f.Concept == "CostOfRevenue").Value.Should().Be(700m);
        FundamentalsScorer.Evaluate(facts).GrossMarginLatest.Should().Be(0.3m, "(1000 - 700) / 1000, not the product-only 450");
    }

    [Fact]
    public async Task EveryTagFailing_IsAFailure_NotNoData_AndIsNotCached()
    {
        // PR 896's limit: a us-gaap fetch that errored on every tag looked like "no us-gaap facts",
        // fell through to IFRS and cached the empty answer for 12 hours.
        var conceptCalls = 0;
        var sut = CreateSut(request =>
        {
            if (request.RequestUri!.Host == "www.sec.gov")
            {
                return Json(BabaTickerMap);
            }

            Interlocked.Increment(ref conceptCalls);
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        });

        var first = await sut.GetTaxonomyFundamentalsAsync("BABA", FundamentalFact.UsGaapTaxonomy);
        var callsAfterFirst = conceptCalls;
        var second = await sut.GetTaxonomyFundamentalsAsync("BABA", FundamentalFact.UsGaapTaxonomy);

        first.Outcome.Should().Be(FundamentalsSourceOutcome.Failed);
        second.Outcome.Should().Be(FundamentalsSourceOutcome.Failed);
        conceptCalls.Should().Be(callsAfterFirst * 2, "a failure is retried, never served from cache");
    }

    [Fact]
    public async Task TickerOutsideTheSecMap_IsNoData_NotSecRegistrant()
    {
        var sut = CreateFixtureSut();

        var result = await sut.GetTaxonomyFundamentalsAsync("NOSUCHTKR", FundamentalFact.UsGaapTaxonomy);

        result.Outcome.Should().Be(FundamentalsSourceOutcome.NoData);
        result.IssuerType.Should().Be(FundamentalsIssuerType.NotSecRegistrant);
    }

    [Fact]
    public async Task FilerWithFundFormsAndNoFacts_IsAnInvestmentFund()
    {
        const string tickerMap = """{"0":{"cik_str":1100663,"ticker":"TLT","title":"iShares Trust"}}""";
        const string submissions = """
            {"filings":{"recent":{
              "form":["NPORT-P","N-CSR","485BPOS"],
              "filingDate":["2026-09-25","2026-08-01","2026-06-30"],
              "reportDate":["2026-07-31","2026-05-31",""],
              "accessionNumber":["0001752724-26-000001","0001133228-26-000002","0001193125-26-000003"],
              "primaryDocument":["a.xml","b.htm","c.htm"],
              "primaryDocDescription":["","",""],
              "isXBRL":[0,0,0]}}}
            """;
        var sut = CreateSut(request =>
        {
            if (request.RequestUri!.Host == "www.sec.gov")
            {
                return Json(tickerMap);
            }

            return request.RequestUri.AbsolutePath.StartsWith("/submissions/", StringComparison.Ordinal)
                ? Json(submissions)
                : new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var result = await sut.GetTaxonomyFundamentalsAsync("TLT", FundamentalFact.UsGaapTaxonomy);

        result.Outcome.Should().Be(FundamentalsSourceOutcome.NoData);
        result.IssuerType.Should().Be(FundamentalsIssuerType.InvestmentFund);
    }

    [Fact]
    public async Task CashFlow_YearToDateDatapoints_BecomeDiscreteQuartersLabelledByTheirOwnFiscalYear()
    {
        // companyconcept shape: cumulative durations from the fiscal-year start, each prior-year figure
        // repeated as a comparative in the next year's filing under that filing's fy.
        const string operating = """
            {"label":"Net cash from operating activities","units":{"USD":[
              {"start":"2024-01-01","end":"2024-03-31","val":100,"accn":"0000000001-24-000001","fy":2024,"fp":"Q1","form":"10-Q"},
              {"start":"2024-01-01","end":"2024-06-30","val":250,"accn":"0000000001-24-000002","fy":2024,"fp":"Q2","form":"10-Q"},
              {"start":"2024-01-01","end":"2024-09-30","val":450,"accn":"0000000001-24-000003","fy":2024,"fp":"Q3","form":"10-Q"},
              {"start":"2024-01-01","end":"2024-12-31","val":700,"accn":"0000000001-25-000001","fy":2024,"fp":"FY","form":"10-K"},
              {"start":"2024-01-01","end":"2024-03-31","val":100,"accn":"0000000001-25-000002","fy":2025,"fp":"Q1","form":"10-Q"},
              {"start":"2025-01-01","end":"2025-03-31","val":120,"accn":"0000000001-25-000002","fy":2025,"fp":"Q1","form":"10-Q"},
              {"start":"2024-01-01","end":"2024-12-31","val":700,"accn":"0000000001-26-000001","fy":2025,"fp":"FY","form":"10-K"}]}}
            """;
        const string broadCapex = """{"label":"Productive assets","units":{"USD":[{"start":"2024-01-01","end":"2024-12-31","val":300,"accn":"0000000001-25-000001","fy":2024,"fp":"FY","form":"10-K"}]}}""";
        const string narrowCapex = """{"label":"PP&E","units":{"USD":[{"start":"2024-01-01","end":"2024-12-31","val":250,"accn":"0000000001-25-000001","fy":2024,"fp":"FY","form":"10-K"}]}}""";
        var sut = CreateSut(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.RequestUri.Host == "www.sec.gov")
            {
                return Json("""{"0":{"cik_str":1234567,"ticker":"ACME","title":"Acme Corp"}}""");
            }

            return path switch
            {
                "/api/xbrl/companyconcept/CIK0001234567/us-gaap/NetCashProvidedByUsedInOperatingActivities.json" => Json(operating),
                "/api/xbrl/companyconcept/CIK0001234567/us-gaap/PaymentsToAcquireProductiveAssets.json" => Json(broadCapex),
                "/api/xbrl/companyconcept/CIK0001234567/us-gaap/PaymentsToAcquirePropertyPlantAndEquipment.json" => Json(narrowCapex),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        });

        var facts = (await sut.GetTaxonomyFundamentalsAsync("ACME", FundamentalFact.UsGaapTaxonomy)).Facts;

        var ocf = facts.Where(f => f.Concept == CashFlowMath.OperatingCashFlowConcept).ToList();
        ocf.Select(f => (f.PeriodEnd, f.FiscalPeriod, f.Value, f.FiscalYear)).Should().BeEquivalentTo(
        [
            (new DateOnly(2025, 3, 31), "Q1", 120m, (int?)2025),
            (new DateOnly(2024, 12, 31), "FY", 700m, (int?)2024),
            (new DateOnly(2024, 12, 31), "Q4", 250m, (int?)2024),
            (new DateOnly(2024, 9, 30), "Q3", 200m, (int?)2024),
            (new DateOnly(2024, 6, 30), "Q2", 150m, (int?)2024),
            (new DateOnly(2024, 3, 31), "Q1", 100m, (int?)2024),
        ]);
        facts.Single(f => f.Concept == CashFlowMath.CapexConcept && f.FiscalPeriod == "FY")
            .Value.Should().Be(250m, "the narrower, later tag wins an overlapping period");
    }

    [Fact]
    public async Task ReturnOnInvestedCapitalInputs_AreReadUnderTheirFriendlyConcepts_AndShortTermBorrowingsIsTheShortTermDebtLine()
    {
        static string Annual(string label, int val) =>
            $$$"""{"label":"{{{label}}}","units":{"USD":[{"end":"2024-12-31","val":{{{val}}},"accn":"0000000001-25-000001","fy":2024,"fp":"FY","form":"10-K"}]}}""";
        const string tax = """{"label":"Income tax","units":{"USD":[{"start":"2024-01-01","end":"2024-12-31","val":40,"accn":"0000000001-25-000001","fy":2024,"fp":"FY","form":"10-K"}]}}""";
        var sut = CreateSut(request =>
        {
            if (request.RequestUri!.Host == "www.sec.gov")
            {
                return Json("""{"0":{"cik_str":1234567,"ticker":"ACME","title":"Acme Corp"}}""");
            }

            return request.RequestUri.AbsolutePath switch
            {
                "/api/xbrl/companyconcept/CIK0001234567/us-gaap/DebtCurrent.json" => Json(Annual("Debt, current", 150)),
                "/api/xbrl/companyconcept/CIK0001234567/us-gaap/LongTermDebtCurrent.json" => Json(Annual("Current LTD", 100)),
                "/api/xbrl/companyconcept/CIK0001234567/us-gaap/CommercialPaper.json" => Json(Annual("Commercial paper", 30)),
                "/api/xbrl/companyconcept/CIK0001234567/us-gaap/ShortTermBorrowings.json" => Json(Annual("Short-term borrowings", 60)),
                "/api/xbrl/companyconcept/CIK0001234567/us-gaap/IncomeTaxExpenseBenefit.json" => Json(tax),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        });

        var facts = (await sut.GetTaxonomyFundamentalsAsync("ACME", FundamentalFact.UsGaapTaxonomy)).Facts;

        facts.Single(f => f.Concept == DerivedFundamentalsMath.CurrentDebtConcept).Value.Should().Be(150m);
        facts.Single(f => f.Concept == DerivedFundamentalsMath.CurrentLongTermDebtConcept).Value.Should().Be(100m);
        facts.Single(f => f.Concept == DerivedFundamentalsMath.ShortTermDebtConcept).Value.Should().Be(60m);
        facts.Single(f => f.Concept == DerivedFundamentalsMath.IncomeTaxExpenseConcept)
            .Should().Match<FundamentalFact>(f => f.Value == 40m && f.FiscalPeriod == "FY" && f.PeriodEnd == new DateOnly(2024, 12, 31));
    }

    [Fact]
    public async Task CommercialPaperAndNotesPayableCurrent_AreReadAsTheirOwnConcepts_NotMergedIntoOneShortTermDebtLine()
    {
        static string Annual(string label, int val) =>
            $$$"""{"label":"{{{label}}}","units":{"USD":[{"end":"2024-12-31","val":{{{val}}},"accn":"0000000001-25-000001","fy":2024,"fp":"FY","form":"10-K"}]}}""";
        var sut = CreateSut(request =>
        {
            if (request.RequestUri!.Host == "www.sec.gov")
            {
                return Json("""{"0":{"cik_str":1234567,"ticker":"ACME","title":"Acme Corp"}}""");
            }

            return request.RequestUri.AbsolutePath switch
            {
                "/api/xbrl/companyconcept/CIK0001234567/us-gaap/NotesPayableCurrent.json" => Json(Annual("Notes payable", 20)),
                "/api/xbrl/companyconcept/CIK0001234567/us-gaap/CommercialPaper.json" => Json(Annual("Commercial paper", 30)),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        });

        var facts = (await sut.GetTaxonomyFundamentalsAsync("ACME", FundamentalFact.UsGaapTaxonomy)).Facts;

        facts.Single(f => f.Concept == DerivedFundamentalsMath.NotesPayableCurrentConcept).Value.Should().Be(20m);
        facts.Single(f => f.Concept == DerivedFundamentalsMath.CommercialPaperConcept).Value.Should().Be(30m);
        facts.Should().NotContain(f => f.Concept == DerivedFundamentalsMath.ShortTermDebtConcept);
    }

    [Fact]
    public async Task ReturnOnEquity_LabelsAYearByTheFilingThatFirstReportedIt_NotItsLaterComparative()
    {
        // The FY2024 10-K repeats the 2023 year-end figures as comparatives tagged fy=2024.
        const string income = """
            {"label":"Net income","units":{"USD":[
              {"end":"2023-12-31","val":90,"accn":"0000000001-24-000001","fy":2023,"fp":"FY","form":"10-K"},
              {"end":"2023-12-31","val":90,"accn":"0000000001-25-000001","fy":2024,"fp":"FY","form":"10-K"},
              {"end":"2024-12-31","val":120,"accn":"0000000001-25-000001","fy":2024,"fp":"FY","form":"10-K"}]}}
            """;
        const string equity = """
            {"label":"Equity","units":{"USD":[
              {"end":"2023-12-31","val":900,"accn":"0000000001-24-000001","fy":2023,"fp":"FY","form":"10-K"},
              {"end":"2023-12-31","val":900,"accn":"0000000001-25-000001","fy":2024,"fp":"FY","form":"10-K"},
              {"end":"2024-12-31","val":1200,"accn":"0000000001-25-000001","fy":2024,"fp":"FY","form":"10-K"}]}}
            """;
        var sut = CreateSut(request =>
        {
            if (request.RequestUri!.Host == "www.sec.gov")
            {
                return Json("""{"0":{"cik_str":1234567,"ticker":"ACME","title":"Acme Corp"}}""");
            }

            return request.RequestUri.AbsolutePath switch
            {
                "/api/xbrl/companyconcept/CIK0001234567/us-gaap/NetIncomeLoss.json" => Json(income),
                "/api/xbrl/companyconcept/CIK0001234567/us-gaap/StockholdersEquity.json" => Json(equity),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        });

        var facts = (await sut.GetTaxonomyFundamentalsAsync("ACME", FundamentalFact.UsGaapTaxonomy)).Facts;
        var roe = DerivedFundamentalsMath.ReturnOnEquity(facts, 5);

        roe.Select(r => (r.PeriodEnd, r.FiscalYear, r.ReturnOnEquity)).Should().Equal(
            (new DateOnly(2024, 12, 31), (int?)2024, (decimal?)0.1m),
            (new DateOnly(2023, 12, 31), (int?)2023, (decimal?)0.1m));
    }

    private const string BabaTickerMap = """{"0":{"cik_str":1577552,"ticker":"BABA","title":"Alibaba Group Holding Ltd"}}""";

    private static FundamentalFact Fact(IReadOnlyList<FundamentalFact> facts, string concept, DateOnly periodEnd)
        => facts.Single(f => f.Concept == concept && f.PeriodEnd == periodEnd);

    // The read run_thesis_monitor makes: the live evaluator, its per-concept window, over the EDGAR chain.
    private async Task<TriggerVerdict> MonitorReadAsync(ThesisInvalidationTrigger trigger, string ticker)
        => await new LiveThesisTriggerEvaluator(CreateEdgarChain(CreateFixtureSut()), new Companion.FakeMarketDataService())
            .EvaluateAsync(trigger, ticker, CaptureDate, entryPrice: null, CancellationToken.None);

    private static FundamentalsChainService CreateEdgarChain(SecEdgarService edgar)
        => new(
            [
                new SecEdgarFundamentalsSource(edgar, FundamentalFact.UsGaapTaxonomy),
                new SecEdgarFundamentalsSource(edgar, FundamentalFact.IfrsTaxonomy),
            ],
            InMemoryFundamentalsHistory.Create(new FixedTimeProvider(CaptureDate)),
            Options.Create(new FundamentalsOptions()),
            new FixedTimeProvider(CaptureDate),
            NullLogger<FundamentalsChainService>.Instance);

    private SecEdgarService CreateFixtureSut() => CreateSut(request =>
    {
        var path = request.RequestUri!.AbsolutePath;
        requestedPaths.Add(path);

        string? file = null;
        if (path.EndsWith("/company_tickers.json", StringComparison.Ordinal))
        {
            file = "company_tickers-subset.json";
        }
        else if (path.StartsWith("/api/xbrl/companyconcept/", StringComparison.Ordinal))
        {
            // /api/xbrl/companyconcept/CIK0001855612/ifrs-full/Revenue.json -> CIK0001855612-ifrs-full-Revenue.json
            file = path["/api/xbrl/companyconcept/".Length..].Replace('/', '-');
        }

        var fullPath = file is null ? null : Path.Combine(FixtureDir, file);
        return fullPath is not null && File.Exists(fullPath)
            ? Json(File.ReadAllText(fullPath))
            : new HttpResponseMessage(HttpStatusCode.NotFound);
    });

    private static SecEdgarService CreateSut(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(SecEdgarService.HttpClientName))
            .Returns(() => new HttpClient(new DelegatingStub(respond)));
        return new SecEdgarService(factory.Object, TimeProvider.System, NullLogger<SecEdgarService>.Instance);
    }

    private static HttpResponseMessage Json(string body)
        => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    // The fact fields that existed before #837 added Taxonomy and provenance, as the pre-20-F snapshot recorded them.
    private sealed record FactShape(
        string Ticker,
        string Concept,
        string Label,
        string Unit,
        decimal Value,
        DateOnly PeriodEnd,
        string? FiscalPeriod,
        int? FiscalYear,
        string Form)
    {
        public static FactShape From(FundamentalFact f)
            => new(f.Ticker, f.Concept, f.Label, f.Unit, f.Value, f.PeriodEnd, f.FiscalPeriod, f.FiscalYear, f.Form);
    }

    private sealed class DelegatingStub(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
