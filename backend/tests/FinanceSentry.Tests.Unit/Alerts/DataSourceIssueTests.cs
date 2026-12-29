namespace FinanceSentry.Tests.Unit.Alerts;

using System.Net;
using System.Text;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Alerts;
using FinanceSentry.Modules.Alerts.Domain.Ports;
using FinanceSentry.Modules.Alerts.Infrastructure.Jobs;
using FinanceSentry.Modules.Research.Application.Services;
using FluentAssertions;
using Hangfire;
using Hangfire.Common;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;

/// <summary>
/// #1630, its stale-data-source half, moved to the shared tracker: a data source that keeps failing to refresh reports one
/// issue per source, adds an occurrence for each later moment, makes no GitHub call and sends no error text. The source is
/// the SEC ticker map, refreshed for real against a stand-in SEC; the scan is built from the Alerts module's own registration
/// and reports to an in-memory tracker.
/// </summary>
public sealed class DataSourceIssueTests : IDisposable
{
    private const string CompanyTickers =
        """{"0":{"cik_str":320193,"ticker":"AAPL","title":"Apple Inc."},"1":{"cik_str":789019,"ticker":"MSFT","title":"MICROSOFT CORP"}}""";

    private static readonly DateTimeOffset Dec1 = new(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);
    private static readonly EdgarTickerMapOptions MapOptions = new() { RetryDelays = [] };

    private readonly FakeTimeProvider _time = new(Dec1);
    private readonly RecordingTracker _tracker = new();
    private readonly EdgarTickerMap _map;
    private Func<HttpResponseMessage> _sec = Answer;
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
            })
            .Build());
        services.RemoveAll<ISyncFailureIssueTracker>();
        services.AddSingleton<ISyncFailureIssueTracker>(_tracker);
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
    public async Task OneFailedRefresh_ReportsNothing()
    {
        // The owner's rule for syncs holds for sources too: one failed request is never reported.
        await _map.GetAsync(SecEdgarService.HttpClientName, CancellationToken.None);
        _time.Advance(TimeSpan.FromHours(25));
        await Refresh(Down);

        await Scan();

        _map.Read().State.Should().Be(DataSourceHealthState.Stale);
        _tracker.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task ASecondFailedRefresh_ReportsOneIssue_WithTheStateAndCount()
    {
        await GoStale();

        await Scan();

        var issue = _tracker.Issues.Should().ContainSingle().Subject;
        issue.Title.Should().Be("Data source failing: sec-edgar");
        var evt = issue.Occurrences.Should().ContainSingle().Subject;
        evt.Fingerprint.Should().Be("data-source-failure:sec-edgar");
        evt.Tags.Should().Contain("source", "sec-edgar").And.Contain("health_state", "stale");
        evt.Facts.Should().Contain("failed_refreshes_in_a_row", "2").And.Contain("last_success_known", "True");
    }

    [Fact]
    public async Task LaterScans_OfTheSameMoment_AddNothing()
    {
        await GoStale();
        await Scan();
        await Scan();
        await Scan();

        _tracker.Events.Should().ContainSingle();
    }

    [Fact]
    public async Task TheCopyAgingPastTheCeiling_AddsAnOccurrenceThatTheSourceIsUnavailable()
    {
        await GoStale();
        await Scan();

        _time.Advance(TimeSpan.FromDays(6));
        await Scan();

        _tracker.Issues.Should().ContainSingle().Which.Occurrences.Should().HaveCount(2)
            .And.Subject.Last().Tags.Should().Contain("health_state", "unavailable");
    }

    [Fact]
    public async Task FailingAgainAfterARecovery_AddsAnOccurrenceToTheSameIssue()
    {
        await GoStale();
        await Scan();
        await Refresh(Answer);
        await Scan();
        _tracker.Events.Should().ContainSingle("a source that recovered has nothing to add");

        _time.Advance(TimeSpan.FromHours(25));
        await Refresh(Down);
        await Refresh(Down);
        await Scan();

        _tracker.Issues.Should().ContainSingle().Which.Occurrences.Should().HaveCount(2);
    }

    [Fact]
    public async Task AMapThatNeverLoaded_IsReportedAsUnavailable()
    {
        await Refresh(Down);
        await Refresh(Down);

        await Scan();

        var evt = _tracker.Events.Should().ContainSingle().Subject;
        evt.Tags.Should().Contain("health_state", "unavailable");
        evt.Facts.Should().Contain("last_success_known", "False");
    }

    [Fact]
    public async Task TheErrorText_IsKeptOutOfTheEvent()
    {
        static HttpResponseMessage Refused() => throw new HttpRequestException("Connection refused (10.0.3.12:3128)");
        await _map.GetAsync(SecEdgarService.HttpClientName, CancellationToken.None);
        _time.Advance(TimeSpan.FromHours(25));
        await Refresh(Refused);
        await Refresh(Refused);

        await Scan();

        _map.Read().Detail.Should().Contain("10.0.3.12:3128", "the reader's detail carries the exception message");
        var evt = _tracker.Events.Should().ContainSingle().Subject;
        evt.Title.Should().NotContain("10.0.3.12");
        evt.Tags.Values.Concat(evt.Facts.Values).Should().NotContain(v => v.Contains("10.0.3.12", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WithoutATracker_NothingIsReported()
    {
        _tracker.IsEnabled = false;
        await GoStale();

        await Scan();

        _tracker.Events.Should().BeEmpty();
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
