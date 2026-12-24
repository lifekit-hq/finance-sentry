namespace FinanceSentry.Tests.Unit.Alerts;

using System.Net;
using System.Text;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Alerts;
using FinanceSentry.Modules.Alerts.Domain.Ports;
using FinanceSentry.Modules.Alerts.Infrastructure.GitHub;
using FinanceSentry.Modules.Alerts.Infrastructure.Jobs;
using FinanceSentry.Modules.Research.Application.Services;
using FluentAssertions;
using Hangfire;
using Hangfire.Common;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;

/// <summary>
/// #1630, its stale-data-source half: a data source that keeps failing to refresh opens one issue per source, comments on
/// the open one for each later moment, and publishes no error text. The source is the SEC ticker map, refreshed for real
/// against a stand-in SEC; the scan is built from the Alerts module's own registration and files to an in-memory GitHub.
/// </summary>
public sealed class DataSourceIssueTests : IDisposable
{
    private const string CompanyTickers =
        """{"0":{"cik_str":320193,"ticker":"AAPL","title":"Apple Inc."},"1":{"cik_str":789019,"ticker":"MSFT","title":"MICROSOFT CORP"}}""";

    private static readonly DateTimeOffset Dec1 = new(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);
    private static readonly EdgarTickerMapOptions MapOptions = new() { RetryDelays = [] };

    private readonly FakeTimeProvider _time = new(Dec1);
    private readonly FakeGitHubIssues _github = new();
    private readonly EdgarTickerMap _map;
    private Func<HttpResponseMessage> _sec = Answer;
    private string _token = "test-token";
    private ServiceProvider? _sp;

    public DataSourceIssueTests()
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(SecEdgarService.HttpClientName)).Returns(() => new HttpClient(new Sec(() => _sec())));
        _map = new EdgarTickerMap(factory.Object, _time, NullLogger.Instance, MapOptions);
    }

    public void Dispose()
    {
        _sp?.Dispose();
        _map.Dispose();
    }

    private static HttpResponseMessage Answer() =>
        new(HttpStatusCode.OK) { Content = new StringContent(CompanyTickers, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Down() => new(HttpStatusCode.ServiceUnavailable);

    private ServiceProvider Build()
    {
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(_time);
        services.AddAlertsModule(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=x",
                ["SyncFailureIssues:Token"] = _token,
                ["SyncFailureIssues:Repository"] = "example/app",
                ["SyncFailureIssues:ApiBaseUrl"] = "https://api.github.test/",
            })
            .Build());
        services.AddHttpClient<ISyncFailureIssueTracker, GitHubSyncFailureIssueTracker>()
            .ConfigurePrimaryHttpMessageHandler(() => _github);
        services.AddSingleton<IDataSourceHealthReader>(_map);
        return services.BuildServiceProvider();
    }

    /// <summary>What a research job does when it reads the map: a refresh once the map is due and past the failure cooldown.</summary>
    private async Task Refresh(Func<HttpResponseMessage> sec)
    {
        _sec = sec;
        _time.Advance(MapOptions.FailureCooldown + TimeSpan.FromSeconds(1));
        await _map.GetAsync(SecEdgarService.HttpClientName, CancellationToken.None);
    }

    private async Task Scan()
    {
        _sp ??= Build();
        await using var scope = _sp.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DataSourceIssueJob>().ExecuteAsync(CancellationToken.None);
    }

    /// <summary>A map loaded on Dec 1 at 03:00, past its 24-hour refresh on Dec 2 at 04:00, then two failed refreshes.</summary>
    private async Task GoStale()
    {
        await _map.GetAsync(SecEdgarService.HttpClientName, CancellationToken.None);
        _time.Advance(TimeSpan.FromHours(25));
        await Refresh(Down);
        await Refresh(Down);
    }

    [Fact]
    public async Task OneFailedRefresh_OpensNoIssue()
    {
        // The owner's rule for syncs holds for sources too: one failed request is never reported.
        await _map.GetAsync(SecEdgarService.HttpClientName, CancellationToken.None);
        _time.Advance(TimeSpan.FromHours(25));
        await Refresh(Down);

        await Scan();

        _map.Read().State.Should().Be(DataSourceHealthState.Stale);
        _github.Issues.Should().BeEmpty();
    }

    [Fact]
    public async Task ASecondFailedRefresh_OpensOneIssue_WithTheStateCountAndDates()
    {
        await GoStale();

        await Scan();

        var issue = _github.Issues.Should().ContainSingle().Subject;
        issue.Title.Should().Be("Data source failing: sec-edgar");
        issue.Labels.Should().Equal("sync-failure");
        issue.Body.Should()
            .Contain("- Source: `sec-edgar`")
            .And.Contain("- State: stale: an older copy is still served")
            .And.Contain("- Failed refreshes in a row: 2")
            .And.Contain("- Last success: 2026-12-01 03:00 UTC")
            .And.Contain("- Last failure: 2026-12-02 04:01 UTC");
        issue.Comments.Should().BeEmpty();
    }

    [Fact]
    public async Task LaterScansAndFailures_OfTheSameStretch_WriteNothingMore()
    {
        await GoStale();
        await Scan();

        await Refresh(Down);
        await Scan();
        await Refresh(Down);
        await Scan();

        _github.Issues.Should().ContainSingle().Which.Comments.Should().BeEmpty();
        _github.Sent.Should().ContainSingle();
    }

    [Fact]
    public async Task TheCopyAgingPastTheCeiling_CommentsThatTheSourceIsUnavailable()
    {
        await GoStale();
        await Scan();

        _time.Advance(TimeSpan.FromDays(6));
        await Scan();

        _github.Issues.Should().ContainSingle().Which.Comments.Should().ContainSingle().Which.Should()
            .Contain("The same data source is failing.")
            .And.Contain("- State: unavailable: nothing usable is served");
    }

    [Fact]
    public async Task FailingAgainAfterARecovery_CommentsOnTheOpenIssue()
    {
        await GoStale();
        await Scan();
        await Refresh(Answer);
        await Scan();
        _github.Issues.Should().ContainSingle().Which.Comments.Should().BeEmpty("a source that recovered has nothing to add");

        _time.Advance(TimeSpan.FromHours(25));
        await Refresh(Down);
        await Refresh(Down);
        await Scan();

        _github.Issues.Should().ContainSingle().Which.Comments.Should().ContainSingle()
            .Which.Should().Contain("- Last success: 2026-12-02 04:01 UTC");
    }

    [Fact]
    public async Task AMapThatNeverLoaded_IsFiledAsUnavailable()
    {
        await Refresh(Down);
        await Refresh(Down);

        await Scan();

        _github.Issues.Should().ContainSingle().Which.Body.Should()
            .Contain("- State: unavailable: nothing usable is served")
            .And.Contain("- Last success: none since the app started");
    }

    [Fact]
    public async Task TheErrorText_IsKeptOutOfTheIssue()
    {
        static HttpResponseMessage Refused() => throw new HttpRequestException("Connection refused (10.0.3.12:3128)");
        await _map.GetAsync(SecEdgarService.HttpClientName, CancellationToken.None);
        _time.Advance(TimeSpan.FromHours(25));
        await Refresh(Refused);
        await Refresh(Refused);

        await Scan();

        _map.Read().Detail.Should().Contain("10.0.3.12:3128", "the reader's detail carries the exception message");
        _github.Sent.Should().ContainSingle().Which.Should().NotContain("10.0.3.12");
    }

    [Fact]
    public async Task WithoutAToken_NothingIsFiled()
    {
        _token = string.Empty;
        await GoStale();

        await Scan();

        _github.Issues.Should().BeEmpty();
    }

    [Fact]
    public async Task ARefusingGitHub_FailsTheRun_AndTheNextRunFiles()
    {
        await GoStale();
        _github.Refusing = true;
        await FluentActions.Invoking(Scan).Should().ThrowAsync<HttpRequestException>();

        _github.Refusing = false;
        _time.Advance(TimeSpan.FromMinutes(15));
        await Scan();

        _github.Issues.Should().ContainSingle();
    }

    [Fact]
    public void TheAlertsModule_SchedulesTheScan()
    {
        var manager = new Mock<IRecurringJobManager>();
        var services = new ServiceCollection();
        services.AddAlertsModule(new ConfigurationBuilder().Build());
        services.AddSingleton(manager.Object);
        using var sp = services.BuildServiceProvider();

        foreach (var registrar in sp.GetServices<IJobRegistrar>())
            registrar.RegisterJobs(sp);

        manager.Verify(m => m.AddOrUpdate(
            DataSourceIssueJob.Id,
            It.Is<Job>(j => j.Type == typeof(DataSourceIssueJob)),
            DataSourceIssueJob.Schedule,
            It.IsAny<RecurringJobOptions>()), Times.Once);
    }

    private sealed class Sec(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond());
    }
}
