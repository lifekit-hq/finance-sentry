namespace FinanceSentry.Modules.Research.Tests.Valuation;

using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Infrastructure.Sources;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;

/// <summary>
/// External-contract tests for the DCF's statement history on the responses Yahoo serves today: fundamentals
/// timeseries recorded on 2026-12-24 with the series list the DCF source asks for.
/// That day Yahoo returned annualTotalRevenue and quarterlyTotalRevenue with no points for every symbol while
/// OperatingRevenue kept four years and five quarters, and every DCF answered INSUFFICIENT_HISTORY (JNJ).
/// Filers that report depletion carried depreciation only in DepreciationAmortizationDepletion and answered
/// CASH_FLOW_UNAVAILABLE (XOM), or had a DepreciationAndAmortization that left depletion out (WPM).
/// PBR, recorded on 2026-12-25, states every point in dollars while its quoteSummary reports debt and cash in reais.
/// E (Eni), recorded on 2026-12-25 with LongTermEquityInvestment added to the list, holds a fifth of its market value
/// in joint ventures and associates.
/// BP, recorded on 2026-12-25 with TotalUnusualItems but not LongTermEquityInvestment in the list, carries the
/// write-offs that cut its pretax income.
/// </summary>
public sealed class YahooDcfInputsSourceRecordedResponseTests
{
    [Fact]
    public async Task Revenue_is_read_from_OperatingRevenue_when_TotalRevenue_has_no_points()
    {
        var inputs = await ReadRecorded("JNJ");

        inputs.Should().NotBeNull();
        inputs!.Annual.Select(p => p.PeriodEnd).Should().Equal(
            new DateOnly(2025, 12, 31), new DateOnly(2024, 12, 31), new DateOnly(2023, 12, 31), new DateOnly(2022, 12, 31));
        inputs.Annual.Select(p => p.Revenue).Should().Equal(
            94_193_000_000m, 88_821_000_000m, 85_159_000_000m, 79_990_000_000m);
        inputs.TtmRevenue.Should().Be(99_335_000_000m, "Q4 2025 .. Q3 2026: 24,564 + 24,062 + 25,310 + 25,399 million");
        inputs.LatestQuarterEnd.Should().Be(new DateOnly(2026, 9, 30));
    }

    [Fact]
    public async Task Depreciation_is_read_from_DepreciationAmortizationDepletion_when_DepreciationAndAmortization_has_no_points()
    {
        var inputs = await ReadRecorded("XOM");

        inputs.Should().NotBeNull();
        inputs!.Annual.Select(p => p.PeriodEnd).Should().Equal(
            new DateOnly(2025, 12, 31), new DateOnly(2024, 12, 31), new DateOnly(2023, 12, 31), new DateOnly(2022, 12, 31));
        inputs.Annual.Select(p => p.DepreciationAndAmortization).Should().Equal(
            [25_993_000_000m, 23_442_000_000m, 20_641_000_000m, 24_040_000_000m],
            "XOM's 10-K DepreciationDepletionAndAmortization, the same four years");
    }

    [Fact]
    public async Task Depreciation_counts_depletion_when_DepreciationAndAmortization_leaves_it_out()
    {
        var inputs = await ReadRecorded("WPM");

        inputs.Should().NotBeNull();
        inputs!.Annual.Select(p => p.DepreciationAndAmortization).Should().Equal(
            [305_166_000m, 248_303_000m, 215_926_000m, 233_539_000m],
            "WPM's DepreciationAndAmortization is corporate depreciation alone (1.277 million in 2025) beside 303.9 million of depletion");
    }

    [Fact]
    public async Task The_history_is_in_the_currency_its_points_name()
    {
        var inputs = await ReadRecorded("PBR", "2026-12-25");

        inputs!.Currency.Should().Be("USD", "Petrobras files its statements in dollars; quoteSummary's financialCurrency is BRL");
    }

    [Fact]
    public async Task Equity_accounted_investments_are_read_from_LongTermEquityInvestment()
    {
        var inputs = await ReadRecorded("E", "2026-12-25");

        inputs!.Annual.Select(p => p.EquityInvestments).Should().Equal(
            [13_155_000_000m, 14_150_000_000m, 12_630_000_000m, 12_092_000_000m],
            "Eni's annual LongTermEquityInvestment points, 2025 back to 2022, in euros");
        inputs.Currency.Should().Be("EUR");
    }

    // The December 2026 tax-rate fix measures a rate above 40% on pretax income before these items: write-offs cut
    // BP's pretax income over the four years to 53,682 million against 36,635 million of tax.
    [Fact]
    public async Task Unusual_items_are_read_from_TotalUnusualItems()
    {
        var inputs = await ReadRecorded("BP", "2026-12-25");

        inputs!.Annual.Select(p => p.UnusualItems).Should().Equal(
            [-5_393_000_000m, -7_084_000_000m, -6_283_000_000m, -27_078_000_000m],
            "BP's total unusual items, 2025 back to 2022");
    }

    // The defect it guards: a filer that changed its reporting currency would be projected, and its growth measured,
    // across two currencies as if they were one.
    [Fact]
    public async Task A_history_whose_points_name_two_currencies_has_no_currency()
    {
        var inputs = await ReadRecorded("PBR", "2026-12-25", recorded =>
        {
            var root = JsonNode.Parse(recorded)!;
            var operatingIncome = root["timeseries"]!["result"]!.AsArray()
                .Single(s => (string)s!["meta"]!["type"]![0]! == "annualOperatingIncome")!;
            operatingIncome["annualOperatingIncome"]![0]!["currencyCode"] = "BRL";
            return root.ToJsonString();
        });

        inputs!.Annual.Should().NotBeEmpty();
        inputs.Currency.Should().BeNull();
    }

    private static async Task<DcfInputs?> ReadRecorded(
        string ticker, string recordedOn = "2026-12-24", Func<string, string>? edit = null)
    {
        var recorded = await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "Unit", "Fixtures", "Yahoo", $"{ticker}-dcf-timeseries-{recordedOn}.json"));
        recorded = edit?.Invoke(recorded) ?? recorded;
        using var sut = new YahooDcfInputsSource(
            YahooAnsweringOnlyTheSeriesAskedFor(recorded),
            new FakeTimeProvider(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero)),
            NullLogger<YahooDcfInputsSource>.Instance);
        return await sut.GetAsync(ticker);
    }

    // Yahoo answers only the series a request's type list names, so a series the source does not ask for
    // never reaches it.
    private static IHttpClientFactory YahooAnsweringOnlyTheSeriesAskedFor(string recorded)
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(YahooFundamentalsSource.HttpClientName))
            .Returns(() => new HttpClient(new RecordedYahoo(recorded)));
        return factory.Object;
    }

    private sealed class RecordedYahoo(string recorded) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var asked = HttpUtility.ParseQueryString(request.RequestUri!.Query)["type"]!.Split(',').ToHashSet();
            var root = JsonNode.Parse(recorded)!;
            var results = root["timeseries"]!["result"]!.AsArray();
            foreach (var series in results.ToList().Where(s => !asked.Contains((string)s!["meta"]!["type"]![0]!)))
            {
                results.Remove(series);
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(root.ToJsonString(), Encoding.UTF8, "application/json"),
            });
        }
    }
}
