namespace FinanceSentry.Tests.Unit.Logging;

using FinanceSentry.API.Logging;
using FinanceSentry.Infrastructure.Observability;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Serilog;
using Serilog.AspNetCore;
using Serilog.Core;
using Serilog.Events;
using Xunit;

/// <summary>
/// The ask to quiet the startup Errors a fresh boot logs: until the Hangfire server registers, every readiness
/// answer logs the <c>hangfire</c> check's Unhealthy result and a 503 request line, both at Error by default.
/// While the API starts they are Information; once it was ready they are Error again, and a failure with another
/// cause stays Error throughout. Health checks run through the real health-check service and the API's Serilog
/// setup; the check stands in for Hangfire's with the description Hangfire's check gives when no server is
/// registered.
/// </summary>
public class StartupLogLevelsTests
{
    private const string NoServer = "0 server registered. Expected minimum 1.";

    private readonly StartupReadiness _startup = new(new FakeTimeProvider());

    [Fact]
    public async Task The_hangfire_checks_unhealthy_result_is_information_while_starting_and_error_once_ready()
    {
        var whileStarting = await CheckLevel("hangfire", () => HealthCheckResult.Unhealthy(NoServer));
        _startup.Answered(HealthStatus.Healthy);
        var onceReady = await CheckLevel("hangfire", () => HealthCheckResult.Unhealthy(NoServer));

        whileStarting.Should().Be(LogEventLevel.Information);
        onceReady.Should().Be(LogEventLevel.Error);
    }

    [Fact]
    public async Task Another_checks_unhealthy_result_stays_error_while_starting()
    {
        var level = await CheckLevel("database", () => HealthCheckResult.Unhealthy("Failed to connect to 127.0.0.1:5432"));

        level.Should().Be(LogEventLevel.Error);
    }

    [Fact]
    public async Task The_hangfire_check_failing_with_an_exception_stays_error_while_starting()
    {
        // Hangfire's check reports a storage it cannot read as Unhealthy with the exception attached.
        var unreachable = new NpgsqlException("Failed to connect to 127.0.0.1:5432");

        var level = await CheckLevel("hangfire", () => HealthCheckResult.Unhealthy(exception: unreachable));

        level.Should().Be(LogEventLevel.Error);
    }

    [Fact]
    public void A_readiness_503_is_information_while_starting_and_error_once_ready()
    {
        var level = RequestLevel();
        var unready = Request(StartupReadiness.Path, StatusCodes.Status503ServiceUnavailable);

        var whileStarting = level(unready, 12.5, null);
        _startup.Answered(HealthStatus.Healthy);
        var onceReady = level(unready, 12.5, null);

        whileStarting.Should().Be(LogEventLevel.Information);
        onceReady.Should().Be(LogEventLevel.Error);
    }

    [Fact]
    public void Another_503_or_a_readiness_request_that_threw_stays_error_while_starting()
    {
        var level = RequestLevel();

        level(Request("/api/v1/accounts", StatusCodes.Status503ServiceUnavailable), 12.5, null)
            .Should().Be(LogEventLevel.Error);
        level(Request(StartupReadiness.Path, StatusCodes.Status503ServiceUnavailable), 12.5, new TimeoutException())
            .Should().Be(LogEventLevel.Error);
    }

    /// <summary>The rule over Serilog's own request level, as the API's request logging uses it.</summary>
    private Func<HttpContext, double, Exception?, LogEventLevel> RequestLevel() =>
        StartupLogLevels.RequestLevel(_startup, new RequestLoggingOptions().GetLevel);

    private static DefaultHttpContext Request(string path, int status)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = path;
        context.Response.StatusCode = status;
        return context;
    }

    private async Task<LogEventLevel> CheckLevel(string name, Func<HealthCheckResult> check)
    {
        var sink = new CapturingSink();
        var configuration = new LoggerConfiguration();
        SerilogConfiguration.Configure(
            new HostBuilderContext(new Dictionary<object, object>()) { Configuration = new ConfigurationBuilder().Build() },
            configuration,
            [sink],
            StartupLogLevels.ExpectedLevel(_startup));

        using var logger = configuration.CreateLogger();
        var services = new ServiceCollection()
            .AddLogging(logging => logging.AddSerilog(logger));
        services.AddHealthChecks().AddCheck(name, check);
        await using var provider = services.BuildServiceProvider();

        await provider.GetRequiredService<HealthCheckService>().CheckHealthAsync();

        return sink.Events.Should().ContainSingle(e => e.Properties.ContainsKey("HealthCheckName"))
            .Subject.Level;
    }

    private sealed class CapturingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }
}
