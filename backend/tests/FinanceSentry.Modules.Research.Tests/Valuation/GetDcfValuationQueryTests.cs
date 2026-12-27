namespace FinanceSentry.Modules.Research.Tests.Valuation;

using System.Text.Json;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Queries;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Application.Services.Fundamentals;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Fundamentals;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FinanceSentry.Modules.Research.Domain.Valuation;
using FinanceSentry.Modules.Research.Tests.Companion;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Xunit;

/// <summary>
/// DCF compose logic (#1269) over synthetic statements: the happy path (grid centres equal the headline, the reverse
/// DCF reproduces the price), every override, every fallback flag, every not-applicable / not-evaluable path with its
/// typed reason and no number, the equity bridge, the exit-multiple cross-check and the short-reply shape.
/// Synthetic target (amounts in millions): revenue 1,000 / 1,100 / 1,200 at a flat 20% operating margin, D&amp;A 5%
/// and capex 6% of revenue, net debt 300 over 100 shares priced at 20, beta 1.0 and a 4% 10-year yield. The tax rate,
/// the base-year flag, the cost-of-debt ceiling, the debt tax shield, and the equity-investments, depreciation and
/// acquired-growth flags run on Yahoo readings of BP, Eni, Equinor, Harbour Energy, Tullow Oil and American Airlines
/// instead.
/// </summary>
[Collection(RateTableCollection.Name)]
public sealed class GetDcfValuationQueryTests : IDisposable
{
    private const decimal Price = 20m;
    private const decimal TenYearYield = 4m;

    // Every conversion here runs on the seed table, the state of a host whose rate feed never answered.
    public GetDcfValuationQueryTests() => CurrencyConverter.ResetToSeed();

    public void Dispose() => CurrencyConverter.ResetToSeed();

    private static DcfAnnualPeriod Year(
        int year, decimal revenue, decimal? tax = null, decimal? interest = null, decimal? workingCapital = null,
        decimal? depreciation = null, decimal? capex = null, decimal margin = 0.20m)
        => new(
            new DateOnly(year, 12, 31), revenue, revenue * margin, tax, tax is null ? null : revenue * 0.175m, null,
            interest, depreciation ?? revenue * 0.05m, capex ?? -revenue * 0.06m, workingCapital);

    // Tax 35 / 40 / 45 over pretax 175 / 192.5 / 210 -> a 20.8% effective rate; working capital -6 / -5 (2025 / 2024).
    private static List<DcfAnnualPeriod> History() =>
    [
        Year(2025, 1200m, tax: 45m, interest: 30m, workingCapital: -6m),
        Year(2024, 1100m, tax: 40m, interest: 28m, workingCapital: -5m),
        Year(2023, 1000m, tax: 35m, interest: null, workingCapital: null),
    ];

    // Yahoo fundamentals timeseries on Dec 25, 2026, in millions of the statements' currency (dollars, euros for Eni):
    // revenue, operating income, tax provision, pretax income, total unusual items, interest, D&A, capex, change in
    // working capital, for BP and Eni equity-accounted investments, for Harbour Energy the share count, cash paid for
    // businesses, goodwill, total assets and cash raised by issuing shares, and for Eni and Tullow Oil interest paid in
    // cash. Each filer's quoteSummary the same day: price, beta, total debt and cash, the implied share count in units
    // of the quoted listing and the market capitalisation.
    private static List<DcfAnnualPeriod> BpHistory() =>
    [
        new(new DateOnly(2025, 12, 31), 189_335m, 15_808m, 6_451m, 7_746m, -5_393m, 5_128m, 17_822m, -13_221m, -4_820m, 20_725m),
        new(new DateOnly(2024, 12, 31), 189_185m, 13_615m, 5_553m, 6_782m, -7_084m, 4_579m, 16_622m, -15_297m, 3_975m, 20_032m),
        new(new DateOnly(2023, 12, 31), 210_130m, 31_049m, 7_869m, 23_749m, -6_283m, 3_826m, 15_928m, -14_285m, -3_338m, 20_249m),
        new(new DateOnly(2022, 12, 31), 241_392m, 41_447m, 16_762m, 15_405m, -27_078m, 2_623m, 14_318m, -12_069m, -6_270m, 20_601m),
    ];

    private static ValuationCurrentMetrics BpMetrics() => Metrics(
        "BP", price: 43.45m, beta: -0.214m, debt: 69_616m, cash: 43_053m, shares: 2_575.7126m, marketCap: 111_914.7m,
        industry: "Oil & Gas Integrated");

    // In millions of euros.
    private static List<DcfAnnualPeriod> EniHistory() =>
    [
        new(new DateOnly(2025, 12, 31), 82_151m, 4_506m, 3_020m, 5_778m, -368m, 8_170m, 7_349m, -9_229m, 2_735m, 13_155m, InterestPaid: 1_269m),
        new(new DateOnly(2024, 12, 31), 88_797m, 6_653m, 3_725m, 6_489m, -2_134m, 8_980m, 7_600m, -8_490m, 1_286m, 14_150m, InterestPaid: 1_130m),
        new(new DateOnly(2023, 12, 31), 93_717m, 9_017m, 5_368m, 10_228m, -501m, 8_113m, 7_479m, -9_215m, 1_811m, 12_630m, InterestPaid: 919m),
        new(new DateOnly(2022, 12, 31), 132_512m, 19_810m, 8_088m, 22_049m, 154m, 9_333m, 7_205m, -8_059m, -1_279m, 12_092m, InterestPaid: 851m),
    ];

    // Eni's quoteSummary the same day: its ADR's dollar price, beta, debt and cash in euros, and the implied share
    // count in ADR units.
    private static ValuationCurrentMetrics EniMetrics() => Metrics(
        "E", price: 52.33m, beta: 0.246m, debt: 39_898m, cash: 20_138m, shares: 1_420.000745m, marketCap: 74_308.64m,
        industry: "Oil & Gas Integrated", financialCurrency: "EUR");

    private static List<DcfAnnualPeriod> EquinorHistory() =>
    [
        new(new DateOnly(2025, 12, 31), 105_242m, 24_730m, 20_030m, 25_088m, 137m, 832m, 12_473m, -13_994m, 1_992m),
        new(new DateOnly(2024, 12, 31), 101_298m, 30_354m, 22_157m, 30_986m, -161m, 1_057m, 9_906m, -12_177m, 2_218m),
        new(new DateOnly(2023, 12, 31), 106_132m, 35_233m, 25_980m, 37_884m, 1_544m, 1_122m, 10_581m, -10_575m, 4_960m),
        new(new DateOnly(2022, 12, 31), 150_262m, 77_741m, 49_861m, 78_604m, 42m, 929m, 6_733m, -8_758m, -4_616m),
    ];

    private static ValuationCurrentMetrics EquinorMetrics() => Metrics(
        "EQNR", price: 38.54m, beta: -0.597m, debt: 29_662m, cash: 23_995m, shares: 2_362.1604m, marketCap: 91_037.7m,
        industry: "Oil & Gas Integrated");

    private static List<DcfAnnualPeriod> HarbourHistory() =>
    [
        new(new DateOnly(2025, 12, 31), 10_091m, 4_133m, 2_983m, 2_801m, -309m, 537m, 2_959m, -1_912m, 55m, null, 1_399.080584m, null, 5_062m, 29_093m, -15m),
        new(new DateOnly(2024, 12, 31), 6_158m, 2_312m, 1_312m, 1_219m, -778m, 344m, 1_745m, -1_322m, -463m, null, 1_430.88586m, -1_044m, 5_062m, 30_277m, -25m),
        new(new DateOnly(2023, 12, 31), 3_715m, 1_223m, 571m, 616m, -189m, 259m, 1_449m, -799m, 412m, null, 764.291125m, 0m, 1_302m, 9_916m, -12m),
        new(new DateOnly(2022, 12, 31), 5_390m, 2_423m, 2_454m, 2_462m, 114m, 199m, 1_546m, -640m, 53m, null, 842.681529m, -19m, 1_327m, 12_566m, -21m),
    ];

    // Quoted in pence on the London Stock Exchange; the market cap is in pounds.
    private static ValuationCurrentMetrics HarbourMetrics() => Metrics(
        "HBR.L", price: 258.4m, beta: -0.215m, debt: 7_675m, cash: 1_670m, shares: 1_469.6687m, marketCap: 3_797.6m,
        industry: "Oil & Gas E&P", currency: "GBp", financialCurrency: "USD");

    private static List<DcfAnnualPeriod> TullowHistory() =>
    [
        new(new DateOnly(2025, 12, 31), 851.2m, 208.9m, 66.5m, -62.7m, -9.0m, 315.3m, 376.0m, -195.6m, -133.8m, InterestPaid: 216.2m),
        new(new DateOnly(2024, 12, 31), 1_287.2m, 646.3m, 228.7m, 173.7m, -197.6m, 341.2m, 444.2m, -224.5m, 25.5m, InterestPaid: 223.2m),
        new(new DateOnly(2023, 12, 31), 1_634.1m, 731.0m, 205.5m, 95.9m, -349.5m, 327.7m, 436.6m, -292.5m, 89.0m, InterestPaid: 240.0m),
        new(new DateOnly(2022, 12, 31), 1_783.1m, 1_033.6m, 393.0m, 442.1m, -298.9m, 335.2m, 425.8m, -306.4m, 47.3m, InterestPaid: 249.0m),
    ];

    // Quoted in pence on the London Stock Exchange; the market cap is in pounds.
    private static ValuationCurrentMetrics TullowMetrics() => Metrics(
        "TLW.L", price: 10.1m, beta: 0.771m, debt: 1_947.4m, cash: 187.5m, shares: 1_515.023041m, marketCap: 153.017344m,
        industry: "Oil & Gas E&P", currency: "GBp", financialCurrency: "USD");

    private static List<DcfAnnualPeriod> AmericanAirlinesHistory() =>
    [
        new(new DateOnly(2025, 12, 31), 50_482m, 1_626m, 79m, 190m, -159m, 1_716m, 2_219m, -3_779m, 974m),
        new(new DateOnly(2024, 12, 31), 50_390m, 3_224m, 308m, 1_154m, -610m, 1_934m, 2_245m, -2_683m, 1_115m),
        new(new DateOnly(2023, 12, 31), 49_324m, 4_005m, 299m, 1_121m, -971m, 2_145m, 2_254m, -2_596m, 309m),
        new(new DateOnly(2022, 12, 31), 45_801m, 1_800m, 59m, 186m, -193m, 1_962m, 2_298m, -2_546m, -177m),
    ];

    private static ValuationCurrentMetrics AmericanAirlinesMetrics() => Metrics(
        "AAL", price: 12.32m, beta: 1.422m, debt: 37_207m, cash: 8_738m, shares: 662.6184m, marketCap: 8_163.5m,
        industry: "Airlines");

    private static ValuationCurrentMetrics Metrics(
        string ticker = "TGT",
        decimal? price = Price,
        decimal? beta = 1.0m,
        decimal? debt = 400m,
        decimal? cash = 100m,
        decimal? shares = 100m,
        decimal? marketCap = 2000m,
        string? industry = "Restaurants",
        string? currency = "USD",
        string? financialCurrency = "USD",
        decimal? ebitda = 300m,
        bool notApplicable = false) => new(
        ticker, price, TrailingPe: null, ForwardPe: null, EvToEbitda: null, DividendYield: null, ConsensusTarget: null,
        IsStale: false, NotApplicable: notApplicable, "Consumer Cyclical", industry, Name: ticker,
        Currency: currency, MarketCap: marketCap,
        Comps: new ValuationCompsInputs(
            ebitda, 1200m, 0.09m, 0.25m, null, 2m, null, debt, cash, shares, financialCurrency),
        Beta: beta);

    private sealed class StubInputs(DcfInputs? inputs) : IDcfInputsSource
    {
        public Task<DcfInputs?> GetAsync(string ticker, CancellationToken ct = default) => Task.FromResult(inputs);
    }

    private sealed class StubFundamentals(FundamentalsCoverage coverage, IReadOnlyList<FundamentalFact>? facts = null) : IFundamentalsService
    {
        public Task<FundamentalsResult> GetFundamentalsAsync(string ticker, int maxPerConcept, CancellationToken ct = default)
            => Task.FromResult(new FundamentalsResult(ticker, facts ?? [], coverage));
    }

    private sealed class StubCloses(IReadOnlyDictionary<string, IReadOnlyList<AdjustedClose>>? bySymbol) : IAdjustedCloseReader
    {
        public Task<IReadOnlyList<AdjustedClose>> GetSinceAsync(string ticker, DateOnly since, CancellationToken ct = default)
            => Task.FromResult(bySymbol is not null && bySymbol.TryGetValue(ticker, out var bars)
                ? (IReadOnlyList<AdjustedClose>)[.. bars.Where(b => b.Date >= since)]
                : []);
    }

    private sealed class StubYield(decimal? yieldPercent) : IMarketDataService
    {
        public Task<IReadOnlyDictionary<string, QuoteCacheEntry>> GetQuotesAsync(
            IReadOnlyCollection<string> tickers, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyDictionary<string, QuoteCacheEntry>>(
                yieldPercent is { } y && tickers.Contains("^TNX")
                    ? new Dictionary<string, QuoteCacheEntry> { ["^TNX"] = new() { Ticker = "^TNX", Price = y } }
                    : new Dictionary<string, QuoteCacheEntry>());

        public Task<IReadOnlyList<DailyClose>> GetDailyClosesAsync(string ticker, DateOnly since, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<DailyClose>>([]);
    }

    private static FundamentalsCoverage Covered => new(FundamentalsCoverageStatus.Covered, null, null, []);

    private static Task<DcfValuationResult> Run(
        ValuationCurrentMetrics? target = null,
        IReadOnlyList<DcfAnnualPeriod>? history = null,
        GetDcfValuationQuery? query = null,
        decimal? yield = TenYearYield,
        FundamentalsCoverage? coverage = null,
        bool noHistory = false,
        DcfInputs? inputs = null,
        IReadOnlyList<FundamentalFact>? secFacts = null,
        IReadOnlyDictionary<string, IReadOnlyList<AdjustedClose>>? closes = null,
        params ValuationCurrentMetrics[] peers)
    {
        var data = new FakeValuationDataService();
        var tgt = target ?? Metrics();
        data.Metrics[tgt.Ticker] = tgt;
        foreach (var peer in peers)
        {
            data.Metrics[peer.Ticker] = peer;
            data.DefaultPeers.Add(peer.Ticker);
        }

        var dcfInputs = noHistory ? null : inputs ?? new DcfInputs(history ?? History(), null, null, tgt.Comps?.FinancialCurrency);
        IQueryHandler<GetCompsValuationQuery, CompsValuationResult> comps = new GetCompsValuationQueryHandler(data);
        var handler = new GetDcfValuationQueryHandler(
            data,
            new StubFundamentals(coverage ?? Covered, secFacts),
            new StubInputs(dcfInputs),
            new StubYield(yield),
            comps,
            Options.Create(new ValuationOptions()),
            TimeProvider.System,
            new StubCloses(closes));
        return handler.Handle(query ?? new GetDcfValuationQuery(tgt.Ticker), default);
    }

    // A peer whose market cap plus its 300 of net debt is `multiple` x its 300 EBITDA.
    private static ValuationCurrentMetrics Peer(string ticker, decimal multiple) => Metrics(ticker, marketCap: (multiple * 300m) - 300m);

    private static ValuationCurrentMetrics[] FourPeers() =>
        [Peer("P1", 8m), Peer("P2", 10m), Peer("P3", 14m), Peer("P4", 16m)];

    private static void NoNumbers(DcfValuationResult r)
    {
        r.Summary.Should().BeNull();
        r.Assumptions.Should().BeNull();
        r.Sensitivity.Should().BeNull();
        r.ExitMultipleCrossCheck.Should().BeNull();
    }

    // --- happy path ---

    [Fact]
    public async Task Happy_path_returns_value_range_implied_growth_and_assumptions()
    {
        var r = await Run(peers: FourPeers());

        r.NotApplicable.Should().BeFalse();
        r.NotEvaluableReason.Should().BeNull();
        var s = r.Summary!;
        s.Price.Should().Be(Price);
        s.ValuePerShare.Should().BeGreaterThan(0m);
        s.UpsidePct.Should().Be(Math.Round((s.ValuePerShare / Price - 1m) * 100m, 1));
        s.RangeLow.Should().BeLessThan(s.ValuePerShare);
        s.RangeHigh.Should().BeGreaterThan(s.ValuePerShare);
        s.HistoricalCagrPct.Should().BeApproximately(9.5m, 0.2m, "1,000 -> 1,200 over two years is 9.5% a year");
        s.TerminalShareOfEvPct.Should().BeInRange(0m, 100m);
        s.ImpliedGrowthPct.Should().NotBeNull();

        var a = r.Assumptions!;
        a.Years.Should().Be(5);
        a.RiskFree.Should().Be(0.04m);
        a.Beta.Should().Be(1.0m);
        a.EquityRiskPremium.Should().Be(0.05m);
        a.OperatingMargin.Should().Be(0.20m);
        a.DepreciationPct.Should().Be(0.05m);
        a.CapexPct.Should().Be(0.06m);
        a.TaxRate.Should().BeApproximately(0.2078m, 0.0005m, "120 tax over 577.5 pretax income");
        a.NwcPctOfRevenueChange.Should().BeApproximately(0.055m, 0.001m, "11 invested over a 200 revenue increase");
        a.Wacc.Should().BeInRange(0.07m, 0.09m, "cost of equity 9%, with a cheaper after-tax debt weighted in");
        a.TerminalGrowth.Should().Be(0.025m);
        a.GrowthPath.Should().HaveCount(5);
        a.GrowthPath[0].Should().BeApproximately(0.095m, 0.002m);
        a.GrowthPath[^1].Should().Be(0.025m, "growth fades to the terminal rate by the last year");
        a.BaseRevenue.Should().Be(1200m);
        r.Sources.Should().Contain(["yahoo:fundamentals-timeseries", "yahoo:quoteSummary", "yahoo:^TNX"]);
        r.Flags.Should().NotContain(DcfFlags.OverridesApplied);
    }

    [Fact]
    public async Task Both_grids_are_5x5_full_recomputes_and_their_centres_equal_the_headline()
    {
        var r = await Run(peers: FourPeers());

        foreach (var grid in new[] { r.Sensitivity!.WaccByGrowth, r.Sensitivity.GrowthByMargin })
        {
            grid.Rows.Should().HaveCount(5);
            grid.Cols.Should().HaveCount(5);
            grid.Values.Should().HaveCount(5).And.OnlyContain(row => row.Count == 5);
            grid.Values[2][2].Should().Be(r.Summary!.ValuePerShare);
        }

        var wacc = r.Sensitivity!.WaccByGrowth;
        wacc.RowAxis.Should().Be("wacc");
        wacc.ColAxis.Should().Be("terminalGrowth");
        wacc.Rows[2].Should().Be(r.Assumptions!.Wacc);
        (wacc.Rows[4] - wacc.Rows[0]).Should().Be(0.02m, "WACC base +/- 1.0pt in 0.5pt steps");
        wacc.Cols[2].Should().Be(r.Assumptions.TerminalGrowth);
        (wacc.Cols[4] - wacc.Cols[0]).Should().Be(0.02m);

        var margin = r.Sensitivity.GrowthByMargin;
        margin.RowAxis.Should().Be("year1Growth");
        margin.ColAxis.Should().Be("operatingMargin");
        (margin.Rows[4] - margin.Rows[0]).Should().Be(0.04m, "year-1 growth base +/- 2pt in 1pt steps");
        margin.Cols[2].Should().Be(0.20m);
        (margin.Cols[4] - margin.Cols[0]).Should().Be(0.04m);

        // value falls as WACC rises and rises with margin
        wacc.Values[0][2].Should().BeGreaterThan(wacc.Values[4][2]!.Value);
        margin.Values[2][4].Should().BeGreaterThan(margin.Values[2][0]!.Value);

        r.Summary!.RangeLow.Should().Be(wacc.Values.SelectMany(v => v).OfType<decimal>().Min());
        r.Summary.RangeHigh.Should().Be(wacc.Values.SelectMany(v => v).OfType<decimal>().Max());
    }

    [Fact]
    public async Task Reverse_dcf_growth_reproduces_the_current_price_within_half_a_percent()
    {
        var r = await Run(peers: FourPeers());
        var a = r.Assumptions!;

        // Rebuild the model from the echoed assumptions and run it at the implied constant growth.
        var drivers = new DcfMath.Drivers(
            a.BaseRevenue, a.OperatingMargin, a.TaxRate, a.DepreciationPct, a.CapexPct, a.NwcPctOfRevenueChange);
        var scenario = new DcfMath.Scenario(
            drivers, DcfMath.ConstantGrowthPath(r.Summary!.ImpliedGrowthPct!.Value / 100m, a.Years), a.Wacc, a.TerminalGrowth);
        var ev = DcfMath.Value(scenario)!.EnterpriseValue;
        var perShare = CompsMath.PerShareFromEnterpriseValue(ev, netDebt: 300m, shares: 100m);

        perShare.Should().BeApproximately(Price, Price * 0.005m + 0.01m);
    }

    // --- not applicable / not evaluable: a typed reason and no number ---

    [Fact]
    public async Task Non_equity_ticker_is_not_applicable()
    {
        var r = await Run(target: Metrics(notApplicable: true));

        r.NotApplicable.Should().BeTrue();
        r.NotEvaluableReason.Should().BeNull();
        NoNumbers(r);
    }

    [Fact]
    public async Task Unknown_ticker_is_data_unavailable()
    {
        var data = new FakeValuationDataService();
        var handler = new GetDcfValuationQueryHandler(
            data, new StubFundamentals(Covered), new StubInputs(null), new StubYield(4m),
            new GetCompsValuationQueryHandler(data), Options.Create(new ValuationOptions()), TimeProvider.System,
            new StubCloses(null));

        var r = await handler.Handle(new GetDcfValuationQuery("nope"), default);

        r.Ticker.Should().Be("NOPE");
        r.NotEvaluableReason.Should().Be(DcfReasons.DataUnavailable);
        NoNumbers(r);
    }

    [Theory]
    [InlineData("Banks - Regional")]
    [InlineData("Insurance - Life")]
    public async Task Banks_and_insurers_are_financial_sector(string industry)
    {
        var r = await Run(target: Metrics(industry: industry));

        r.NotEvaluableReason.Should().Be(DcfReasons.FinancialSector);
        NoNumbers(r);
    }

    [Fact]
    public async Task A_coverage_status_other_than_covered_passes_through_unchanged()
    {
        var coverage = new FundamentalsCoverage(
            FundamentalsCoverageStatus.NoSourceAvailable, null, "sec-edgar-us-gaap: nothing; yahoo-finance: nothing", []);

        var r = await Run(coverage: coverage);

        r.NotEvaluableReason.Should().Be(FundamentalsCoverageStatus.NoSourceAvailable);
        r.Detail.Should().Be("sec-edgar-us-gaap: nothing; yahoo-finance: nothing");
        NoNumbers(r);
    }

    [Fact]
    public async Task Negative_latest_operating_income_is_no_operating_profit()
    {
        var history = new List<DcfAnnualPeriod>
        {
            Year(2025, 1200m, margin: -0.05m), Year(2024, 1100m), Year(2023, 1000m),
        };

        var r = await Run(history: history);

        r.NotEvaluableReason.Should().Be(DcfReasons.NoOperatingProfit);
        NoNumbers(r);
    }

    [Fact]
    public async Task Fewer_than_three_usable_years_is_insufficient_history()
    {
        var r = await Run(history: History().Take(2).ToList());

        r.NotEvaluableReason.Should().Be(DcfReasons.InsufficientHistory);
        NoNumbers(r);
    }

    [Fact]
    public async Task Missing_depreciation_or_capex_is_cash_flow_unavailable_not_zero()
    {
        var noCapex = History().Select(p => p with { CapitalExpenditure = null }).ToList();

        var r = await Run(history: noCapex);

        r.NotEvaluableReason.Should().Be(DcfReasons.CashFlowUnavailable);
        NoNumbers(r);
    }

    [Fact]
    public async Task No_statement_history_or_no_price_is_not_evaluable()
    {
        (await Run(noHistory: true)).NotEvaluableReason.Should().Be(DcfReasons.DataUnavailable);
        (await Run(target: Metrics(price: null))).NotEvaluableReason.Should().Be(DcfReasons.PriceUnavailable);
    }

    [Fact]
    public async Task Missing_beta_or_yield_is_not_evaluable_unless_wacc_is_overridden()
    {
        (await Run(target: Metrics(beta: null))).NotEvaluableReason.Should().Be(DcfReasons.BetaUnavailable);
        (await Run(yield: null)).NotEvaluableReason.Should().Be(DcfReasons.RiskFreeUnavailable);

        var overridden = await Run(
            target: Metrics(beta: null), yield: null, query: new GetDcfValuationQuery("TGT", Wacc: 0.09m));

        overridden.NotEvaluableReason.Should().BeNull();
        overridden.Assumptions!.Wacc.Should().Be(0.09m);
        overridden.Assumptions.RiskFree.Should().BeNull("the source had none and the override made it unnecessary");
        overridden.Assumptions.Beta.Should().BeNull();
    }

    // --- input fill: a missing line falls to the next source the app reads, flagged ---

    // A year-end balance sheet from SEC EDGAR, which Yahoo's quote summary lacks, sized to the synthetic target's own
    // 400 of debt (300 long-term, 100 current) and 100 of cash; Fiserv's real lines are in LatestAnnualDebtAndCashTests.
    private static List<FundamentalFact> SecBalanceSheet(string unit = "USD") =>
    [
        new("TGT", DerivedFundamentalsMath.LongTermDebtConcept, "LongTermDebt", unit, 300m, new DateOnly(2025, 12, 31), "FY", 2025, "10-K"),
        new("TGT", DerivedFundamentalsMath.CurrentLongTermDebtConcept, "CurrentLongTermDebt", unit, 100m, new DateOnly(2025, 12, 31), "FY", 2025, "10-K"),
        new("TGT", DerivedFundamentalsMath.CashConcept, "CashAndEquivalents", unit, 100m, new DateOnly(2025, 12, 31), "FY", 2025, "10-K"),
    ];

    [Fact]
    public async Task Debt_and_cash_missing_from_the_quote_summary_come_from_the_latest_sec_balance_sheet_and_say_so()
    {
        var withYahooDebt = await Run(peers: FourPeers());

        var r = await Run(target: Metrics(debt: null, cash: null), secFacts: SecBalanceSheet(), peers: FourPeers());

        r.NotEvaluableReason.Should().BeNull();
        r.Summary!.ValuePerShare.Should().Be(withYahooDebt.Summary!.ValuePerShare, "the same net debt of 300 gives the same value");
        r.Flags.Should().Contain(DcfFlags.DebtCashFromSec).And.NotContain(CompsFlags.NetDebtUnavailable);
        r.Sources.Should().Contain("sec-edgar:xbrl");
        withYahooDebt.Flags.Should().NotContain(DcfFlags.DebtCashFromSec);
    }

    [Fact]
    public async Task Debt_and_cash_missing_everywhere_stay_an_equity_bridge_refusal()
    {
        (await Run(target: Metrics(debt: null, cash: null))).NotEvaluableReason.Should().Be(DcfReasons.EquityBridgeUnavailable);

        var inEuros = await Run(target: Metrics(debt: null, cash: null), secFacts: SecBalanceSheet("EUR"));
        inEuros.NotEvaluableReason.Should().Be(DcfReasons.EquityBridgeUnavailable, "the SEC lines are not in the statements' currency");
    }

    [Fact]
    public async Task Debt_and_cash_from_yahoo_are_never_replaced_by_the_sec_lines()
    {
        var r = await Run(secFacts: SecBalanceSheet());

        r.Flags.Should().NotContain(DcfFlags.DebtCashFromSec);
        r.Sources.Should().NotContain("sec-edgar:xbrl");
    }

    // Twelve-month-end closes for `months` completed months, each month moving `multiple` times SPY's return.
    private static readonly decimal[] SpyMonthlyReturns =
        [0.012m, -0.031m, 0.044m, 0.007m, -0.018m, 0.026m, 0.039m, -0.052m, 0.015m, 0.021m, -0.009m, 0.033m];

    private static IReadOnlyDictionary<string, IReadOnlyList<AdjustedClose>> MonthlyCloses(string ticker, decimal multiple, int months)
    {
        var firstOfThisMonth = new DateOnly(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
        var spy = new List<AdjustedClose>();
        var own = new List<AdjustedClose>();
        decimal spyClose = 400m, ownClose = 50m;
        for (var i = months; i >= 0; i--)
        {
            var monthEnd = firstOfThisMonth.AddMonths(-i).AddDays(-1);
            if (i < months)
            {
                var r = SpyMonthlyReturns[(months - i) % SpyMonthlyReturns.Length];
                spyClose *= 1m + r;
                ownClose *= 1m + (multiple * r);
            }

            spy.Add(new AdjustedClose(monthEnd, spyClose));
            own.Add(new AdjustedClose(monthEnd, ownClose));
        }

        return new Dictionary<string, IReadOnlyList<AdjustedClose>> { ["SPY"] = spy, [ticker] = own };
    }

    [Fact]
    public async Task A_beta_missing_from_yahoo_is_measured_against_spy_from_stored_monthly_closes_and_flagged()
    {
        var r = await Run(target: Metrics(beta: null), closes: MonthlyCloses("TGT", multiple: 1.5m, months: 58));

        r.NotEvaluableReason.Should().BeNull();
        r.Assumptions!.Beta.Should().BeApproximately(1.5m, 0.01m, "every month of the stock moves 1.5 times SPY's month");
        r.Flags.Should().Contain(DcfFlags.BetaMeasured);
        r.Sources.Should().Contain("radar:daily-bars");
    }

    [Fact]
    public async Task A_beta_over_less_than_three_years_of_months_is_not_measured()
    {
        var r = await Run(target: Metrics(beta: null), closes: MonthlyCloses("TGT", multiple: 1.5m, months: 24));

        r.NotEvaluableReason.Should().Be(DcfReasons.BetaUnavailable);
        r.Flags.Should().NotContain(DcfFlags.BetaMeasured);
    }

    [Fact]
    public async Task Yahoos_beta_is_kept_when_it_has_one_and_so_is_a_wacc_override()
    {
        var closes = MonthlyCloses("TGT", multiple: 1.5m, months: 58);

        var yahoo = await Run(closes: closes);
        var overridden = await Run(target: Metrics(beta: null), closes: closes, query: new GetDcfValuationQuery("TGT", Wacc: 0.09m));

        yahoo.Assumptions!.Beta.Should().Be(1.0m);
        yahoo.Flags.Should().NotContain(DcfFlags.BetaMeasured);
        overridden.Flags.Should().NotContain(DcfFlags.BetaMeasured);
    }

    // Airbnb's capex: 25 million in 2021 and 2022 (0.30% of 2022's 8,399 million revenue), then no line from 2023.
    private static List<DcfAnnualPeriod> AirbnbHistory() =>
    [
        Year(2025, 12_200m, capex: 0m) with { CapitalExpenditure = null },
        Year(2024, 11_102m, capex: 0m) with { CapitalExpenditure = null },
        Year(2023, 9_917m, capex: 0m) with { CapitalExpenditure = null },
        Year(2022, 8_399m, capex: -25m),
    ];

    [Fact]
    public async Task Capex_with_no_figure_in_the_three_year_window_is_the_last_year_that_reported_it_and_says_so()
    {
        var r = await Run(history: AirbnbHistory());

        r.NotEvaluableReason.Should().BeNull();
        r.Assumptions!.CapexPct.Should().BeApproximately(0.003m, 0.0001m, "25 over 8,399 of revenue");
        r.Flags.Should().Contain(DcfFlags.CapexFromEarlierYear);
    }

    [Fact]
    public async Task Capex_in_the_window_is_averaged_as_before_and_not_flagged()
    {
        var r = await Run();

        r.Assumptions!.CapexPct.Should().Be(0.06m);
        r.Flags.Should().NotContain(DcfFlags.CapexFromEarlierYear);
    }

    [Fact]
    public async Task Capex_missing_in_every_year_stays_cash_flow_unavailable()
    {
        var none = AirbnbHistory().Select(p => p with { CapitalExpenditure = null }).ToList();

        (await Run(history: none)).NotEvaluableReason.Should().Be(DcfReasons.CashFlowUnavailable);
    }

    [Fact]
    public async Task Terminal_growth_at_or_above_wacc_is_refused()
    {
        var r = await Run(query: new GetDcfValuationQuery("TGT", Wacc: 0.05m, TerminalGrowth: 0.05m));

        r.NotEvaluableReason.Should().Be(DcfReasons.TerminalGrowthNotBelowWacc);
        NoNumbers(r);
    }

    [Fact]
    public async Task Debt_beyond_the_enterprise_value_is_negative_equity_value()
    {
        var r = await Run(target: Metrics(debt: 400_000m, cash: 0m));

        r.NotEvaluableReason.Should().Be(DcfReasons.NegativeEquityValue);
        NoNumbers(r);
    }

    // --- equity bridge ---

    [Fact]
    public async Task Missing_debt_and_cash_cannot_be_bridged_and_missing_shares_is_named()
    {
        var noDebt = await Run(target: Metrics(debt: null));
        noDebt.NotEvaluableReason.Should().Be(DcfReasons.EquityBridgeUnavailable);
        noDebt.Flags.Should().Contain(CompsFlags.NetDebtUnavailable);

        var noShares = await Run(target: Metrics(shares: null, marketCap: null));
        noShares.NotEvaluableReason.Should().Be(DcfReasons.SharesUnavailable);
    }

    [Fact]
    public async Task Shares_fall_back_to_market_cap_over_price_with_a_flag()
    {
        var r = await Run(target: Metrics(shares: null, marketCap: 2000m));

        r.NotEvaluableReason.Should().BeNull();
        r.Flags.Should().Contain(DcfFlags.SharesFromMarketCap);
        r.Summary!.ValuePerShare.Should().Be((await Run()).Summary!.ValuePerShare, "2,000 / 20 is the same 100 shares");
    }

    [Fact]
    public async Task A_reporting_currency_other_than_the_quote_currency_is_converted_and_flagged()
    {
        var converted = await Run(target: Metrics(financialCurrency: "EUR"));
        converted.Flags.Should().Contain(DcfFlags.FxSeedRate).And.NotContain(DcfFlags.FxConverted);

        var unknown = await Run(target: Metrics(financialCurrency: "ZZZ"));
        unknown.NotEvaluableReason.Should().Be(DcfReasons.EquityBridgeUnavailable);
        unknown.Flags.Should().Contain(DcfFlags.FxUnknown);
    }

    // The defect: Petrobras states dollars in its statement history while quoteSummary gives its debt and cash in
    // reais, and the DCF subtracted the reais from a dollar enterprise value as if they were dollars.
    [Fact]
    public async Task Dollar_statements_with_a_euro_balance_sheet_are_worth_the_same_balance_sheet_in_dollars()
    {
        var inDollars = await Run();

        var r = await Run(
            target: Metrics(debt: 400m / 1.08m, cash: 100m / 1.08m, financialCurrency: "EUR"),
            inputs: new DcfInputs(History(), null, null, Currency: "USD"));

        r.Flags.Should().Contain(DcfFlags.FxSeedRate, "the euros convert on the seed's 1.08 dollars a euro");
        r.Assumptions!.Wacc.Should().Be(inDollars.Assumptions!.Wacc, "400 dollars of debt at 30 of interest either way");
        r.Summary!.ValuePerShare.Should().BeApproximately(
            inDollars.Summary!.ValuePerShare, 0.01m, "debt of 370.37 and cash of 92.59 euros are 400 and 100 dollars at 1.08");
    }

    [Fact]
    public async Task Statements_that_do_not_name_one_currency_are_not_bridged()
    {
        var r = await Run(inputs: new DcfInputs(History(), null, null, Currency: null));

        r.NotEvaluableReason.Should().Be(DcfReasons.EquityBridgeUnavailable);
        r.Flags.Should().Contain(DcfFlags.FxUnknown);
        NoNumbers(r);
    }

    [Fact]
    public async Task A_euro_reporter_quoted_in_dollars_is_worth_the_euro_value_times_the_euro_dollar_rate()
    {
        var inEuros = (await Run()).Summary!.ValuePerShare;

        var r = await Run(target: Metrics(price: Price * 1.08m, financialCurrency: "EUR"));

        r.Summary!.ValuePerShare.Should().BeApproximately(inEuros * 1.08m, 0.02m, "a 20 euro price is 21.60 dollars at 1.08, the same WACC weights");
    }

    [Fact]
    public async Task A_pence_quote_with_sterling_financials_is_worth_a_hundred_times_the_pound_value()
    {
        var inPounds = (await Run()).Summary!.ValuePerShare;

        var r = await Run(target: Metrics(price: Price * 100m, currency: "GBp", financialCurrency: "GBP"));

        r.Flags.Should().NotContain([DcfFlags.FxConverted, DcfFlags.FxSeedRate]);
        r.Summary!.ValuePerShare.Should().BeApproximately(inPounds * 100m, 0.5m, "2,000p is 20 pounds: the same WACC weights, the value in pence");
        r.Summary.Price.Should().Be(Price * 100m);
    }

    [Fact]
    public async Task A_pence_quote_with_euro_financials_converts_through_pounds_and_pence()
    {
        var inEuros = (await Run()).Summary!.ValuePerShare;

        var r = await Run(target: Metrics(price: Price * 100m * 1.08m / 1.27m, currency: "GBp", financialCurrency: "EUR"));

        r.Summary!.ValuePerShare.Should().BeApproximately(inEuros * 100m * 1.08m / 1.27m, 0.5m, "euros to pounds at 1.08 / 1.27, then to pence");
    }

    // --- fallbacks and flags ---

    [Fact]
    public async Task Missing_tax_cost_of_debt_and_working_capital_fall_back_with_flags()
    {
        var bare = History().Select(p => p with
        {
            TaxProvision = null, PretaxIncome = null, InterestExpense = null, ChangeInWorkingCapital = null,
        }).ToList();

        var r = await Run(history: bare);

        r.Flags.Should().Contain([DcfFlags.TaxRateDefaulted, DcfFlags.CostOfDebtDefaulted, DcfFlags.NwcAssumedZero]);
        r.Assumptions!.TaxRate.Should().Be(0.21m);
        r.Assumptions.NwcPctOfRevenueChange.Should().Be(0m);
    }

    // The December 2026 tax-rate fix: write-offs cut BP's pretax income but not its tax, so its rate on pretax income
    // (68%) is nearly twice the 36% of operating income it pays. Measured before unusual items it lands near that.
    [Fact]
    public async Task A_rate_above_forty_percent_that_write_offs_inflate_is_measured_before_unusual_items()
    {
        var r = await Run(target: BpMetrics(), history: BpHistory(), yield: 5.03m);

        r.Assumptions!.TaxRate.Should().Be(0.3681m, "36,635 of tax over 99,520 of pretax income before unusual items");
        r.Flags.Should().Contain(DcfFlags.TaxRateBeforeUnusualItems)
            .And.NotContain([DcfFlags.TaxRateCapped, DcfFlags.TaxRateDefaulted]);
    }

    // The same fix: a filer taxed at a real high rate keeps it. Equinor pays Norway's 78% petroleum tax, and its
    // unusual items are small, so its own rate survives the second measure.
    [Fact]
    public async Task A_real_high_tax_rate_is_kept_once_measured_before_unusual_items()
    {
        var r = await Run(target: EquinorMetrics(), history: EquinorHistory(), yield: 5.03m);

        r.Assumptions!.TaxRate.Should().Be(0.6902m, "118,028 of tax over 171,000 of pretax income before unusual items");
        r.Flags.Should().Contain(DcfFlags.TaxRateBeforeUnusualItems)
            .And.NotContain([DcfFlags.TaxRateCapped, DcfFlags.TaxRateDefaulted]);
    }

    // The owner's ruling of December 2026: a rate above the cap shows heavy taxation, so the DCF cuts it to the cap
    // instead of taxing the filer at the 21% default. The cap sits above the 78% petroleum rates of Norway and the
    // United Kingdom now that the rate is measured before write-offs.
    [Fact]
    public async Task A_tax_rate_still_above_eighty_percent_is_cut_to_eighty_not_replaced_with_the_default()
    {
        var r = await Run(target: HarbourMetrics(), history: HarbourHistory(), yield: 5.03m);

        r.Assumptions!.TaxRate.Should().Be(0.80m, "7,320 of tax over 8,260 of pretax income before unusual items is 89%");
        r.Flags.Should().Contain([DcfFlags.TaxRateBeforeUnusualItems, DcfFlags.TaxRateCapped])
            .And.NotContain(DcfFlags.TaxRateDefaulted);
    }

    // The tax-rate fix measures before unusual items only above 40%: below it most unusual charges are deductible, so
    // taking them out of pretax income but not out of the tax would understate the rate (American Airlines' would read
    // 16%).
    [Fact]
    public async Task A_rate_at_or_below_forty_percent_stays_on_pretax_income_as_reported()
    {
        var r = await Run(target: AmericanAirlinesMetrics(), history: AmericanAirlinesHistory(), yield: 5.03m);

        r.Assumptions!.TaxRate.Should().Be(0.2810m, "745 of tax over 2,651 of pretax income as reported");
        r.Flags.Should().NotContain([DcfFlags.TaxRateBeforeUnusualItems, DcfFlags.TaxRateCapped, DcfFlags.TaxRateDefaulted]);
    }

    // The defect behind Eni's DCF of December 2026: its interest line held 8,170 million euros of finance charges
    // beside 7,196 million of finance income, 20.5% of its debt, a rate no borrower pays; it paid 1,269 million of
    // interest that year. BP's 7.4% the same day is a borrowing rate and is kept.
    [Fact]
    public async Task An_interest_rate_more_than_ten_points_over_the_yield_is_replaced_with_the_default_cost_of_debt()
    {
        var eni = await Run(target: EniMetrics(), history: EniHistory(), yield: 5.03m);

        eni.Assumptions!.Wacc.Should().Be(
            0.0640m,
            "7.03% on 68,804 of equity in euros and 7.03% x (1 - 40%) on 19,760 of net debt; 8,170 over 39,898 would give 8.20%, "
            + "and the 15.03% ceiling 7.47%");
        eni.Flags.Should().Contain(DcfFlags.CostOfDebtDefaulted).And.NotContain(DcfFlags.CostOfDebtCapped);

        var bp = await Run(target: BpMetrics(), history: BpHistory(), yield: 5.03m);

        bp.Assumptions!.Wacc.Should().Be(0.0657m, "5,128 over 69,616 of debt is 7.37%, under 5.03% + 10pt, after tax 4.65% on 26,563 of net debt");
        bp.Flags.Should().NotContain(DcfFlags.CostOfDebtDefaulted);
    }

    // The defect behind Tullow Oil's DCF of December 2026, 29 times its price: its 315 million dollars of interest was
    // 16.2% of its debt, over the ceiling, so the 7.03% default replaced the rate of a borrower whose notes pay a 10.25%
    // cash coupon. It paid 216 million of that interest in cash, more than half, where Eni paid 16% of its line.
    [Fact]
    public async Task An_interest_rate_over_the_ceiling_that_was_mostly_paid_in_cash_is_cut_to_the_ceiling_not_defaulted()
    {
        var tullow = await Run(target: TullowMetrics(), history: TullowHistory(), yield: 5.03m);

        tullow.Assumptions!.Wacc.Should().Be(
            0.0900m,
            "8.89% on 194.3 of equity in dollars and the 15.03% ceiling x (1 - 40%) on 1,759.9 of net debt; the 7.03% default "
            + "gives 4.68% and the 16.19% line 9.63%");
        tullow.Flags.Should().Contain(DcfFlags.CostOfDebtCapped).And.NotContain(DcfFlags.CostOfDebtDefaulted);
    }

    // The defect behind Harbour Energy's DCF of December 2026, 45 times its price: the after-tax cost of debt shielded
    // interest at its 80% petroleum rate, though the United Kingdom's and Norway's special taxes do not deduct interest.
    // American Airlines' 28.1% is an ordinary rate and shields its interest whole.
    [Fact]
    public async Task Interest_is_shielded_at_no_more_than_an_ordinary_corporate_rate_of_forty_percent()
    {
        var harbour = await Run(target: HarbourMetrics(), history: HarbourHistory(), yield: 5.03m);

        harbour.Assumptions!.TaxRate.Should().Be(0.80m, "the cash flows keep the filer's own rate");
        harbour.Assumptions.Wacc.Should().Be(
            0.0546m,
            "7.03% on 4,823 of equity in dollars and 537 over 7,675 of debt, 7.00% x (1 - 40%), on 6,005 of net debt; an 80% shield gives 3.91%");
        harbour.Flags.Should().Contain(DcfFlags.DebtTaxShieldCapped);

        var airline = await Run(target: AmericanAirlinesMetrics(), history: AmericanAirlinesHistory(), yield: 5.03m);

        airline.Assumptions!.Wacc.Should().Be(
            0.0528m,
            "12.14% on 8,163 of equity and 1,716 over 37,207 of debt, 4.61% x (1 - 28.1%), on 28,469 of net debt; a 40% shield gives 4.86%");
        airline.Flags.Should().NotContain(DcfFlags.DebtTaxShieldCapped);
    }

    // The 10-year yield at the end of 2020, and debt that costs 30 of interest on 16,000: a balance sheet mostly of
    // near-free debt is the way a computed WACC still falls under 1% once equity is floored at the cost of debt.
    [Fact]
    public async Task A_computed_wacc_below_one_percent_is_raised_to_the_floor_with_the_flag()
    {
        var cheapDebt = Metrics(debt: 16_000m, cash: 1_000m);

        var r = await Run(target: cheapDebt, yield: 0.91m);

        r.Assumptions!.Wacc.Should().Be(
            0.01m,
            "a 5.91% cost of equity on 2,000 of equity and 0.15% after-tax debt on 15,000 of net debt weigh to 0.83%");
        r.Flags.Should().Contain(DcfFlags.WaccFloored).And.NotContain(DcfFlags.CostOfEquityFloored);
    }

    // The owner's ruling of December 2026: shareholders are paid after lenders, so the cost of equity never sits under
    // the default cost of debt (risk-free + 2pt). The beta is one oil major's Yahoo reading on a day the yield was 5.03%.
    [Fact]
    public async Task A_beta_that_puts_equity_under_the_default_cost_of_debt_is_raised_to_it_with_the_flag()
    {
        var netCash = Metrics(beta: -0.209m, debt: 100m, cash: 400m);

        var r = await Run(target: netCash, yield: 5.03m);

        r.Assumptions!.Wacc.Should().Be(0.0703m, "5.03% + -0.209 x 5% is 3.99%, under 5.03% + 2pt; with net cash WACC is the cost of equity");
        r.Assumptions.Beta.Should().Be(-0.209m, "the result shows Yahoo's beta, not one backed out of the floor");
        r.Flags.Should().Contain(DcfFlags.CostOfEquityFloored).And.NotContain(DcfFlags.WaccFloored);
    }

    // A consumer-goods maker's Yahoo beta the same day: low, but it keeps equity above the cost of debt.
    [Fact]
    public async Task A_beta_that_keeps_equity_above_the_default_cost_of_debt_is_used_as_it_is()
    {
        var netCash = Metrics(beta: 0.45m, debt: 100m, cash: 400m);

        var r = await Run(target: netCash, yield: 5.03m);

        r.Assumptions!.Wacc.Should().Be(0.0728m, "5.03% + 0.45 x 5% is 7.28%, above 5.03% + 2pt");
        r.Flags.Should().NotContain(DcfFlags.CostOfEquityFloored);
    }

    [Fact]
    public async Task A_normal_computed_wacc_is_not_floored()
    {
        var r = await Run();

        r.Assumptions!.Wacc.Should().BeGreaterThan(0.01m);
        r.Flags.Should().NotContain(DcfFlags.WaccFloored);
    }

    private static List<DcfAnnualPeriod> HistoryWithWorkingCapital(decimal change) =>
    [
        Year(2025, 1200m, workingCapital: change),
        Year(2024, 1100m, workingCapital: change),
        Year(2023, 1000m),
    ];

    [Fact]
    public async Task A_working_capital_ratio_beyond_the_revenue_change_is_assumed_zero_with_the_flag()
    {
        var flatRevenue = new List<DcfAnnualPeriod>
        {
            Year(2025, 1010m, workingCapital: -50m),
            Year(2024, 1005m, workingCapital: -50m),
            Year(2023, 1000m),
        };

        var r = await Run(history: flatRevenue);

        r.Flags.Should().Contain(DcfFlags.NwcAssumedZero);
        r.Assumptions!.NwcPctOfRevenueChange.Should().Be(0m, "100 invested over a 10 revenue increase is 10x, beyond 1");
    }

    [Theory]
    [InlineData(-100, 1)]
    [InlineData(100, -1)]
    [InlineData(-110, 1.1)]
    [InlineData(110, -1.1)]
    public async Task A_working_capital_ratio_at_or_just_past_plus_or_minus_one_is_kept_only_at_the_bound(int change, double ratio)
    {
        var r = await Run(history: HistoryWithWorkingCapital(change));

        if (Math.Abs(ratio) <= 1d)
        {
            r.Flags.Should().NotContain(DcfFlags.NwcAssumedZero);
            r.Assumptions!.NwcPctOfRevenueChange.Should().Be((decimal)ratio);
        }
        else
        {
            r.Flags.Should().Contain(DcfFlags.NwcAssumedZero);
            r.Assumptions!.NwcPctOfRevenueChange.Should().Be(0m);
        }
    }

    // The plan's rule (#1269): net tax credits over the profitable years are no rate to project, so the default is used.
    [Fact]
    public async Task A_negative_tax_rate_is_replaced_with_the_default()
    {
        var credits = History().Select(p => p with { TaxProvision = -p.PretaxIncome * 0.1m }).ToList();

        var r = await Run(history: credits);

        r.Flags.Should().Contain(DcfFlags.TaxRateDefaulted).And.NotContain(DcfFlags.TaxRateCapped);
        r.Assumptions!.TaxRate.Should().Be(0.21m);
    }

    [Fact]
    public async Task Net_cash_leaves_wacc_equal_to_the_cost_of_equity_and_needs_no_cost_of_debt()
    {
        var r = await Run(target: Metrics(debt: 100m, cash: 500m));

        r.Assumptions!.Wacc.Should().Be(0.09m, "4% + 1.0 x 5%");
        r.Flags.Should().NotContain(DcfFlags.CostOfDebtDefaulted);
    }

    [Fact]
    public async Task A_historical_cagr_above_the_cap_is_clamped_to_year_one_growth_of_twenty_five_percent()
    {
        var fast = new List<DcfAnnualPeriod> { Year(2025, 2000m), Year(2024, 1300m), Year(2023, 1000m) };

        var r = await Run(history: fast);

        r.Flags.Should().Contain(DcfFlags.GrowthCapped);
        r.Assumptions!.GrowthPath[0].Should().Be(0.25m);
        r.Summary!.HistoricalCagrPct.Should().BeGreaterThan(25m, "the reported CAGR stays the real one");
    }

    [Fact]
    public async Task Terminal_growth_is_capped_at_the_risk_free_rate()
    {
        var r = await Run(yield: 2m);

        r.Assumptions!.TerminalGrowth.Should().Be(0.02m);
        r.Flags.Should().Contain(DcfFlags.TerminalGrowthCapped);
    }

    [Fact]
    public async Task A_terminal_value_carrying_most_of_the_answer_is_flagged()
    {
        var heavy = await Run(query: new GetDcfValuationQuery("TGT", Wacc: 0.06m, TerminalGrowth: 0.05m));

        heavy.Summary!.TerminalShareOfEvPct.Should().BeGreaterThan(75m);
        heavy.Flags.Should().Contain(DcfFlags.TerminalHeavy);
    }

    [Fact]
    public async Task A_stale_annual_period_uses_trailing_twelve_month_revenue_as_the_base_year()
    {
        var inputs = new DcfInputs(History(), TtmRevenue: 1300m, LatestQuarterEnd: new DateOnly(2026, 9, 30), Currency: "USD");

        var r = await Run(inputs: inputs);

        r.Flags.Should().Contain(DcfFlags.BaseYearTtm);
        r.Assumptions!.BaseRevenue.Should().Be(1300m);

        var fresh = await Run(inputs: new DcfInputs(History(), 1300m, new DateOnly(2026, 2, 28), "USD"));
        fresh.Flags.Should().NotContain(DcfFlags.BaseYearTtm, "only 2 months past the annual period");
        fresh.Assumptions!.BaseRevenue.Should().Be(1200m);
    }

    // The response names the input behind a value far from the price (December 2026): BP's four quarters to September
    // 2026 ran a quarter above its 2025 revenue after an oil price rise, and every projected year grows from them.
    [Fact]
    public async Task A_trailing_base_more_than_a_fifth_from_the_latest_annual_revenue_is_flagged()
    {
        var toSeptember = new DcfInputs(BpHistory(), TtmRevenue: 237_142m, LatestQuarterEnd: new DateOnly(2026, 9, 30), Currency: "USD");

        var r = await Run(target: BpMetrics(), inputs: toSeptember, yield: 5.03m);

        r.Assumptions!.BaseRevenue.Should().Be(237_142m);
        r.Flags.Should().Contain([DcfFlags.BaseYearTtm, DcfFlags.BaseYearFarFromAnnual], "237,142 is 25% above 2025's 189,335");

        var toJune = new DcfInputs(BpHistory(), TtmRevenue: 217_163m, LatestQuarterEnd: new DateOnly(2026, 6, 30), Currency: "USD");

        var june = await Run(target: BpMetrics(), inputs: toJune, yield: 5.03m);

        june.Flags.Should().Contain(DcfFlags.BaseYearTtm).And.NotContain(DcfFlags.BaseYearFarFromAnnual, "217,163 is 15% above 189,335");
    }

    // The response names the input behind a value far from the price (December 2026): the value leaves out Eni's
    // joint ventures and associates, 13,155 million euros at book beside a DCF equity value of about 17,900 million.
    // BP's 20,725 million stand beside about 267,800 million, under a tenth.
    [Fact]
    public async Task Equity_accounted_investments_of_a_tenth_of_the_equity_value_or_more_are_flagged()
    {
        var eni = await Run(target: EniMetrics(), history: EniHistory(), yield: 5.03m);

        eni.Flags.Should().Contain(DcfFlags.EquityInvestmentsOmitted);

        var bp = await Run(target: BpMetrics(), history: BpHistory(), yield: 5.03m);

        bp.Flags.Should().NotContain(DcfFlags.EquityInvestmentsOmitted);
    }

    // The response names the input behind a value far from the price (December 2026): Harbour Energy's depreciation,
    // 32.2% of revenue against 20.6% for capex, is cash every projected year and the terminal value add back without
    // reinvesting it. BP's 8.6% against 7.3% is a smaller part of its cash flow.
    [Fact]
    public async Task Depreciation_above_capex_of_a_quarter_of_free_cash_flow_or_more_is_flagged()
    {
        var harbour = await Run(target: HarbourMetrics(), history: HarbourHistory(), yield: 5.03m);

        harbour.Flags.Should().Contain(
            DcfFlags.DepreciationAboveCapex,
            "the 11.6% excess is 61% of a free cash flow before working capital of 37.1% x (1 - 80%) + 11.6% of revenue");

        var bp = await Run(target: BpMetrics(), history: BpHistory(), yield: 5.03m);

        bp.Flags.Should().NotContain(
            DcfFlags.DepreciationAboveCapex,
            "the 1.3% excess is 17% of a free cash flow before working capital of 10.1% x (1 - 36.8%) + 1.3% of revenue");
    }

    // The defect behind Harbour Energy's DCF of December 2026: year-1 growth started at its 23.2% revenue CAGR from
    // 2022 to 2025, which spans its 2024 purchase of Wintershall Dea's fields, and no flag named it.
    [Fact]
    public async Task A_revenue_cagr_that_spans_an_acquisition_is_named()
    {
        var harbour = await Run(target: HarbourMetrics(), history: HarbourHistory(), yield: 5.03m);

        harbour.Flags.Should().Contain(
            DcfFlags.GrowthIncludesAcquisitions,
            "in 2024 its shares rose 87% and its total assets 205% with no cash raised, and it paid 1,044 for businesses, 28% of its 2023 revenue");
    }

    // --- overrides ---

    [Fact]
    public async Task Overrides_replace_the_assumptions_and_are_echoed_back()
    {
        var r = await Run(query: new GetDcfValuationQuery(
            "TGT", Growth: 0.12m, OperatingMargin: 0.18m, Wacc: 0.095m, TerminalGrowth: 0.03m, Years: 7));

        var a = r.Assumptions!;
        a.Wacc.Should().Be(0.095m);
        a.TerminalGrowth.Should().Be(0.03m);
        a.OperatingMargin.Should().Be(0.18m);
        a.Years.Should().Be(7);
        a.GrowthPath.Should().HaveCount(7);
        a.GrowthPath[0].Should().Be(0.12m);
        a.GrowthPath[^1].Should().Be(0.03m);
        r.Flags.Should().Contain(DcfFlags.OverridesApplied);
        r.Sensitivity!.GrowthByMargin.Cols[2].Should().Be(0.18m);
        r.Sensitivity.GrowthByMargin.Values[2][2].Should().Be(r.Summary!.ValuePerShare);
    }

    [Theory]
    [InlineData(8.0, null, null, null, null)]
    [InlineData(null, 0.0, null, null, null)]
    [InlineData(null, 5.0, null, null, null)]
    [InlineData(null, null, 9.0, null, null)]
    [InlineData(null, null, null, 2.5, null)]
    [InlineData(null, null, null, null, 2)]
    [InlineData(null, null, null, null, 11)]
    public async Task An_override_outside_its_range_is_invalid_not_clamped(
        double? growth, double? margin, double? wacc, double? terminalGrowth, int? years)
    {
        var r = await Run(query: new GetDcfValuationQuery(
            "TGT", (decimal?)growth, (decimal?)margin, (decimal?)wacc, (decimal?)terminalGrowth, years));

        r.NotEvaluableReason.Should().Be(DcfReasons.InvalidOverride);
        r.Detail.Should().NotBeNullOrEmpty();
        NoNumbers(r);
    }

    // --- exit-multiple cross-check ---

    [Fact]
    public async Task Exit_multiple_cross_check_uses_the_peer_median_ev_to_ebitda()
    {
        var r = await Run(peers: FourPeers());

        // peers at 8x, 10x, 14x, 16x EBITDA -> median 12x
        var x = r.ExitMultipleCrossCheck!;
        x.EvToEbitda.Should().Be(12m);
        x.UnavailableReason.Should().BeNull();

        var a = r.Assumptions!;
        var drivers = new DcfMath.Drivers(
            a.BaseRevenue, a.OperatingMargin, a.TaxRate, a.DepreciationPct, a.CapexPct, a.NwcPctOfRevenueChange);
        var ev = DcfMath.EnterpriseValueAtExitMultiple(new DcfMath.Scenario(drivers, a.GrowthPath, a.Wacc, a.TerminalGrowth), 12m)!.Value;
        x.ValuePerShare.Should().BeApproximately(CompsMath.PerShareFromEnterpriseValue(ev, 300m, 100m)!.Value, 0.05m);
        r.Sources.Should().Contain("yahoo:recommendationsbysymbol");
        r.Flags.Should().NotContain(DcfFlags.ExitMultipleUnavailable);
    }

    [Fact]
    public async Task Exit_multiple_is_unavailable_with_a_reason_when_comps_has_too_few_peers()
    {
        var r = await Run(peers: [Peer("P1", 8m), Peer("P2", 10m)]);

        r.NotEvaluableReason.Should().BeNull("the cross-check is secondary: the headline stands");
        r.Summary.Should().NotBeNull();
        r.ExitMultipleCrossCheck!.EvToEbitda.Should().BeNull();
        r.ExitMultipleCrossCheck.ValuePerShare.Should().BeNull();
        r.ExitMultipleCrossCheck.UnavailableReason.Should().Be(CompsReasons.InsufficientPeers);
        r.Flags.Should().Contain(DcfFlags.ExitMultipleUnavailable);
    }

    // --- the short reply ---

    [Fact]
    public async Task The_default_reply_fits_in_summary_plus_flags()
    {
        var r = await Run(peers: FourPeers());

        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(r, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        var root = doc.RootElement;

        root.EnumerateObject().Select(p => p.Name).Should().Equal(
            "ticker", "notApplicable", "name", "currency", "notEvaluableReason", "detail", "summary", "assumptions",
            "sensitivity", "exitMultipleCrossCheck", "flags", "sources", "retrievedAt");
        root.GetProperty("summary").EnumerateObject().Select(p => p.Name).Should().Equal(
            "valuePerShare", "price", "upsidePct", "rangeLow", "rangeHigh", "impliedGrowthPct", "historicalCagrPct",
            "terminalShareOfEvPct");
        root.GetProperty("sensitivity").EnumerateObject().Select(p => p.Name).Should().Equal("waccByGrowth", "growthByMargin");
        root.GetProperty("sensitivity").GetProperty("waccByGrowth").EnumerateObject().Select(p => p.Name).Should().Equal(
            "rowAxis", "colAxis", "rows", "cols", "values");
        root.GetProperty("flags").ValueKind.Should().Be(JsonValueKind.Array);
    }
}
