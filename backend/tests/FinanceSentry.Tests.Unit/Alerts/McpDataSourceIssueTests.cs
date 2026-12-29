namespace FinanceSentry.Tests.Unit.Alerts;

using System.Net;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Mcp;
using FinanceSentry.Mcp.Tools;
using FinanceSentry.Modules.Alerts;
using FinanceSentry.Modules.Alerts.Domain.Ports;
using FinanceSentry.Modules.Alerts.Infrastructure.Jobs;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain.Exceptions;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;

/// <summary>
/// #1630, for the MCP host: its SEC ticker map is its own, held in its memory, so a map only it fails to load is reported by
/// the MCP host itself, through the same scan and tracker port as the API's. The host is built from its own registration
/// (<see cref="McpHttpHost.AddServices"/>); its map is read through the get_recent_filings tool against a SEC that does not
/// answer, the scan runs on the host's own timer, and the report goes to an in-memory tracker.
/// </summary>
public sealed class McpDataSourceIssueTests : IAsyncDisposable
{
    // The API scans every 15 minutes (DataSourceIssueJob.Schedule, */15), and this host scans on the same period.
    private static readonly TimeSpan ScanPeriod = TimeSpan.FromMinutes(15);

    private static readonly EdgarTickerMapOptions MapOptions = new() { RetryDelays = [] };

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 1, 3, 0, 0, TimeSpan.Zero));
    private readonly RecordingTracker _tracker = new();
    private readonly IHttpClientFactory _secDown;
    private readonly SecEdgarService _mcpSec;
    private readonly ServiceProvider _mcp;
    private readonly IHostedService _scanner;

    public McpDataSourceIssueTests()
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(SecEdgarService.HttpClientName))
            .Returns(() => new HttpClient(new Sec(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))));
        _secDown = factory.Object;
        _mcpSec = new SecEdgarService(_secDown, _time, NullLogger<SecEdgarService>.Instance, MapOptions);
        var services = McpHost();
        _mcp = services.BuildServiceProvider(validateScopes: true);

        // Built from its own registration alone: the host's other hosted services need what this graph leaves out.
        var scanner = services.Single(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(DataSourceIssueScanner));
        _scanner = (IHostedService)ActivatorUtilities.CreateInstance(_mcp, scanner.ImplementationType!);
    }

    public async ValueTask DisposeAsync()
    {
        await _scanner.StopAsync(CancellationToken.None);
        await _mcp.DisposeAsync();
        _mcpSec.Dispose();
    }

    private static IConfiguration Config() => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = "Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=1",
            ["Deduplication:MasterKeyBase64"] = "MDEyMzQ1Njc4OUFCQ0RFRg==",
            ["Jwt:Secret"] = "test-jwt-secret-key-for-mcp-data-source-tests-minimum-32-chars",
        })
        .Build();

    private ServiceCollection McpHost()
    {
        var services = new ServiceCollection();
        var config = Config();
        services.AddSingleton(config);
        services.AddLogging();
        McpHttpHost.AddServices(services, config);
        services.RemoveAll<TimeProvider>();
        services.AddSingleton<TimeProvider>(_time);
        services.RemoveAll<SecEdgarService>();
        services.AddSingleton(_mcpSec);
        services.RemoveAll<ISyncFailureIssueTracker>();
        services.AddSingleton<ISyncFailureIssueTracker>(_tracker);
        return services;
    }

    /// <summary>What Ledger's get_recent_filings call does in the MCP host while SEC does not answer.</summary>
    private async Task ReadFilingsInTheMcpHost()
    {
        await using var scope = _mcp.CreateAsyncScope();
        var tool = scope.ServiceProvider.GetRequiredService<GetRecentFilingsTool>();
        await FluentActions.Invoking(() => tool.ExecuteAsync("AAPL")).Should().ThrowAsync<EdgarSourceUnavailableException>();
    }

    /// <summary>Two failed refreshes of the MCP host's map, past the failure cooldown between them.</summary>
    private async Task FailTheMcpHostsMapTwice()
    {
        await ReadFilingsInTheMcpHost();
        _time.Advance(MapOptions.FailureCooldown + TimeSpan.FromSeconds(1));
        await ReadFilingsInTheMcpHost();
    }

    /// <summary>The API's own scan of its own map, failed twice, as its recurring job runs it.</summary>
    private async Task TheApiFilesItsOwnMap()
    {
        using var apiMap = new EdgarTickerMap(_secDown, _time, NullLogger.Instance, MapOptions);
        await apiMap.GetAsync(SecEdgarService.HttpClientName, CancellationToken.None);
        _time.Advance(MapOptions.FailureCooldown + TimeSpan.FromSeconds(1));
        await apiMap.GetAsync(SecEdgarService.HttpClientName, CancellationToken.None);

        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(_time);
        services.AddAlertsModule(Config());
        services.RemoveAll<ISyncFailureIssueTracker>();
        services.AddSingleton<ISyncFailureIssueTracker>(_tracker);
        services.AddSingleton<IDataSourceHealthReader>(apiMap);
        await using var api = services.BuildServiceProvider();
        await using var scope = api.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DataSourceIssueJob>().ExecuteAsync(CancellationToken.None);
    }

    [Fact]
    public async Task TwoFailedRefreshesOfTheMcpHostsMap_ReportTheMcpHostsOwnIssue_WithinFifteenMinutes()
    {
        await _scanner.StartAsync(CancellationToken.None);
        await FailTheMcpHostsMapTwice();

        _time.Advance(ScanPeriod);
        await _tracker.WaitForEventsAsync(1);

        var issue = _tracker.Issues.Should().ContainSingle().Subject;
        issue.Title.Should().Be("Data source failing: sec-edgar in finance-sentry-mcp");
        var evt = issue.Occurrences.Should().ContainSingle().Subject;
        evt.Fingerprint.Should().Be("data-source-failure:sec-edgar@finance-sentry-mcp");
        evt.Tags.Should().Contain("process", "finance-sentry-mcp").And.Contain("health_state", "unavailable");
        evt.Facts.Should().Contain("failed_refreshes_in_a_row", "2");
    }

    [Fact]
    public async Task WhileTheApisIssueForTheSameSourceExists_TheMcpHostReportsItsOwn()
    {
        await TheApiFilesItsOwnMap();
        _tracker.Issues.Should().ContainSingle().Which.Title.Should().Be("Data source failing: sec-edgar");

        await _scanner.StartAsync(CancellationToken.None);
        await FailTheMcpHostsMapTwice();
        _time.Advance(ScanPeriod);
        await _tracker.WaitForEventsAsync(2);

        _tracker.Issues.Select(i => i.Title).Should()
            .Equal("Data source failing: sec-edgar", "Data source failing: sec-edgar in finance-sentry-mcp");
        _tracker.Issues[0].Occurrences.Should().ContainSingle("the API's issue is the API's map, not this host's");
    }

    private sealed class Sec(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond());
    }
}
