namespace FinanceSentry.Modules.Research.Tests.Valuation;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research.Application.Queries;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FinanceSentry.Modules.Research.Domain.Valuation;
using FluentAssertions;
using Xunit;

// The DCF's input fill: a line the provider lacks falls to the next source the app already reads, flagged, never to a zero.
public sealed partial class GetDcfValuationQueryTests
{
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
}
