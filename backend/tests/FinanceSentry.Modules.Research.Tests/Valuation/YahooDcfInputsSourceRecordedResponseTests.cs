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

    private static async Task<DcfInputs?> ReadRecorded(string ticker)
    {
        var recorded = await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "Unit", "Fixtures", "Yahoo", $"{ticker}-dcf-timeseries-2026-12-24.json"));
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
