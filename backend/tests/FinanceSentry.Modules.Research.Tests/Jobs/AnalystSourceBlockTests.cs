namespace FinanceSentry.Modules.Research.Tests.Jobs;

using System.Net;
using System.Text;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Infrastructure.Observability.Hangfire;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Repositories;
using FinanceSentry.Modules.Research.Infrastructure.Jobs;
using FinanceSentry.Modules.Research.Infrastructure.Sources;
using FluentAssertions;
using Hangfire;
using Hangfire.InMemory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Moq.Protected;
using Xunit;

/// <summary>
/// The error tracker's report of the nightly analyst-actions run: MarketBeat's ratings page answers it with 403 Forbidden
/// every night, and its failure alert stopped firing because the failure streak lived in the api process, which
/// restarts between nightly runs. Each <see cref="NightlyRunAsync"/> is a fresh process: a new health
/// and job over the same Hangfire storage, the durable store the streak is kept in.
/// </summary>
[Collection(JobStorageCollection.Name)]
public sealed class AnalystSourceBlockTests
{
    private const string MarketBeatAlertProvider = "analyst-actions:marketbeat";

    private static readonly Guid OwnerId = Guid.NewGuid();

    public AnalystSourceBlockTests() => JobStorage.Current = new InMemoryStorage();

    [Fact]
    public async Task A_forbidden_ratings_page_reads_as_a_blocked_source()
    {
        var source = new MarketBeatAnalystActionsSource(
            ChallengeAnsweringClients(), NullLogger<MarketBeatAnalystActionsSource>.Instance);

        var fetch = () => source.FetchAsync([]);

        (await fetch.Should().ThrowAsync<AnalystSourceBlockedException>())
            .Which.Message.Should().Contain("403");
    }

    [Fact]
    public async Task A_block_on_two_nights_in_a_row_raises_the_alert_though_the_api_restarted_between_them()
    {
        var alerts = new Mock<IAlertGeneratorService>();

        await NightlyRunAsync(alerts.Object, NullLogger<AnalystActionsIngestionJob>.Instance);
        alerts.Verify(a => a.GenerateSyncFailureAlertAsync(
            It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<SyncFailureClass>(), It.IsAny<CancellationToken>()), Times.Never,
            "one failed night is not yet a failing source");

        await NightlyRunAsync(alerts.Object, NullLogger<AnalystActionsIngestionJob>.Instance);
        alerts.Verify(a => a.GenerateSyncFailureAlertAsync(
            OwnerId, MarketBeatAlertProvider, null, null,
            It.IsAny<string?>(), It.IsAny<SyncFailureClass>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_blocked_stretch_logs_one_error_without_a_stack_trace_and_warns_on_its_other_nights()
    {
        var logger = new Mock<ILogger<AnalystActionsIngestionJob>>();

        for (var night = 1; night <= 3; night++)
        {
            await NightlyRunAsync(new Mock<IAlertGeneratorService>().Object, logger.Object);
        }

        logger.Verify(l => l.Log(
            LogLevel.Error, It.IsAny<EventId>(), It.Is<It.IsAnyType>((v, _) => $"{v}".Contains("marketbeat")),
            null, It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once,
            "the error tracker gets the blocked source once, on the night its alert is due");
        logger.Verify(l => l.Log(
            LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        logger.Verify(l => l.Log(
            LogLevel.Warning, It.IsAny<EventId>(), It.Is<It.IsAnyType>((v, _) => $"{v}".Contains("marketbeat")),
            null, It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Exactly(2));
    }

    private static async Task NightlyRunAsync(IAlertGeneratorService alerts, ILogger<AnalystActionsIngestionJob> logger)
    {
        var universe = new Mock<IAnalystUniverseService>();
        universe.Setup(u => u.SyncAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new AnalystUniverseMember { Ticker = "MU", Reason = UniverseReason.Holding, Active = true }]);

        var banking = new Mock<IBankingTotalsReader>();
        banking.Setup(b => b.GetActiveUserIdsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([OwnerId]);

        var valuation = new Mock<IValuationDataService>();
        valuation.Setup(v => v.GetCurrentMetricsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ValuationCurrentMetrics?)null);

        var job = new AnalystActionsIngestionJob(
            universe.Object,
            [new MarketBeatAnalystActionsSource(ChallengeAnsweringClients(), NullLogger<MarketBeatAnalystActionsSource>.Instance)],
            new Mock<IAnalystActionRepository>().Object,
            new AnalystSourceHealth(new HangfireJobFailureStreakStore()),
            banking.Object,
            alerts,
            valuation.Object,
            new Mock<IValuationSnapshotRepository>().Object,
            new Mock<IRecommendationTrendsService>().Object,
            new Mock<IRecommendationTrendRepository>().Object,
            logger);

        await job.ExecuteAsync();
    }

    // What the production server gets from https://www.marketbeat.com/ratings/, read with curl under the client's own
    // user agent: Cloudflare's managed challenge page, which a plain HTTP client cannot pass.
    private static IHttpClientFactory ChallengeAnsweringClients()
    {
        var handler = new Mock<HttpMessageHandler>();
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(() =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.Forbidden)
                {
                    Content = new StringContent(
                        "<!DOCTYPE html><html lang=\"en-US\"><head><title>Just a moment...</title></head><body></body></html>",
                        Encoding.UTF8,
                        "text/html"),
                };
                response.Headers.Add("cf-mitigated", "challenge");
                response.Headers.Add("Server", "cloudflare");
                return response;
            });

        var clients = new Mock<IHttpClientFactory>();
        clients.Setup(f => f.CreateClient(MarketBeatAnalystActionsSource.HttpClientName))
            .Returns(() => new HttpClient(handler.Object, disposeHandler: false));
        return clients.Object;
    }
}
