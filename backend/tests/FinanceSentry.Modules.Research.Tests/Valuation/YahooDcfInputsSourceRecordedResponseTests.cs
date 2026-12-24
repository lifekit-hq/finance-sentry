namespace FinanceSentry.Modules.Research.Tests.Valuation;

using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;
using FinanceSentry.Modules.Research.Infrastructure.Sources;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;

/// <summary>
/// External-contract test for the DCF's statement history on the response Yahoo serves today: JNJ's
/// fundamentals timeseries, recorded on 2026-12-24 with the series list the DCF source asks for.
/// That day Yahoo returned annualTotalRevenue and quarterlyTotalRevenue with no points for every symbol while
/// OperatingRevenue kept four years and five quarters, and every DCF answered INSUFFICIENT_HISTORY.
/// </summary>
public sealed class YahooDcfInputsSourceRecordedResponseTests
{
    private static readonly string RecordedResponse = File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Unit", "Fixtures", "Yahoo", "JNJ-dcf-timeseries-2026-12-24.json"));

    [Fact]
    public async Task Revenue_is_read_from_OperatingRevenue_when_TotalRevenue_has_no_points()
    {
        using var sut = new YahooDcfInputsSource(
            YahooAnsweringOnlyTheSeriesAskedFor(),
            new FakeTimeProvider(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero)),
            NullLogger<YahooDcfInputsSource>.Instance);

        var inputs = await sut.GetAsync("JNJ");

        inputs.Should().NotBeNull();
        inputs!.Annual.Select(p => p.PeriodEnd).Should().Equal(
            new DateOnly(2025, 12, 31), new DateOnly(2024, 12, 31), new DateOnly(2023, 12, 31), new DateOnly(2022, 12, 31));
        inputs.Annual.Select(p => p.Revenue).Should().Equal(
            94_193_000_000m, 88_821_000_000m, 85_159_000_000m, 79_990_000_000m);
        inputs.TtmRevenue.Should().Be(99_335_000_000m, "Q4 2025 .. Q3 2026: 24,564 + 24,062 + 25,310 + 25,399 million");
        inputs.LatestQuarterEnd.Should().Be(new DateOnly(2026, 9, 30));
    }

    // Yahoo answers only the series a request's type list names, so a series the source does not ask for
    // never reaches it.
    private static IHttpClientFactory YahooAnsweringOnlyTheSeriesAskedFor()
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(YahooFundamentalsSource.HttpClientName))
            .Returns(() => new HttpClient(new RecordedYahoo(RecordedResponse)));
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
