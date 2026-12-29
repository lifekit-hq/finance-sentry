namespace FinanceSentry.Tests.Unit.ErrorReporting;

using System.Text.Json;
using FinanceSentry.API.Errors;
using FinanceSentry.Infrastructure.ErrorReporting;
using FinanceSentry.Modules.BankSync.Infrastructure.Monobank;
using FluentAssertions;
using Sentry;
using Sentry.Extensibility;
using Sentry.Protocol.Envelopes;
using FinanceSentry.Infrastructure.Observability;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;
using Xunit;

/// <summary>
/// The ask: unhandled exceptions plus Serilog events at Error and above reach the tracker, Information events
/// travel as breadcrumbs, the release is the deployed commit, the environment is production, and nothing carries an
/// amount, an account number or a provider's response body. The real SDK and Serilog sink run against a transport that
/// keeps what would be sent.
/// </summary>
public sealed class ErrorTrackerPipelineTests : IDisposable
{
    private const string Commit = "7a4324ea0e5d4c0b9ad1f9d1d0b3a1e6c2f8b9d4";
    private static readonly Guid ConnectionId = Guid.Parse("0f6c7f1e-52c1-4a1c-9d3e-5a1c7bb0a0aa");
    private readonly RecordingTransport _transport = new();
    private readonly IDisposable _sdk;
    private readonly Serilog.Core.Logger _logger;

    public ErrorTrackerPipelineTests()
    {
        _sdk = SentrySdk.Init(options =>
        {
            options.Dsn = "http://0123456789abcdef0123456789abcdef@bugsink.invalid:8000/1";
            // As the deploy sets them (docker-compose.prod.yml).
            options.Release = Commit;
            options.Environment = "production";
            ErrorTracker.Apply(options, "finance-sentry-api");
            options.Transport = _transport;
            options.AutoSessionTracking = false;
        });
        _logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.Sentry(ErrorTracker.ApplySink)
            .CreateLogger();
    }

    [Fact]
    public async Task An_error_with_an_exception_is_one_scrubbed_event_with_the_release_and_the_earlier_information_as_breadcrumb()
    {
        _logger.Information("Sync started for account {AccountId}", Guid.Parse("0f6c7f1e-52c1-4a1c-9d3e-5a1c7bb0a0aa"));
        _logger.Information("Fetched balance {Balance} for {Iban}", 1234.56m, "IE29AIBK93115212345678");

        _logger.Error(
            new InvalidOperationException("Provider returned balance 1,234.56 for IE29 AIBK 9311 5212 3456 78"),
            "Sync failed for {Iban} with {Balance}", "IE29AIBK93115212345678", 1234.56m);
        await SentrySdk.FlushAsync(TimeSpan.FromSeconds(5));

        var json = _transport.Events().Should().ContainSingle().Subject;
        var root = json.RootElement;
        root.GetProperty("release").GetString().Should().Be(Commit);
        root.GetProperty("environment").GetString().Should().Be("production");
        root.GetProperty("level").GetString().Should().Be("error");
        // No address, name or email of the sender: at most the SDK's anonymous installation id.
        if (root.TryGetProperty("user", out var user))
            user.EnumerateObject().Select(property => property.Name).Should().BeSubsetOf(["id"]);
        root.GetProperty("exception").GetProperty("values")[0].GetProperty("type").GetString()
            .Should().Be("System.InvalidOperationException");
        root.GetProperty("breadcrumbs").GetArrayLength().Should().Be(2);
        var text = json.RootElement.GetRawText();
        // Needles only a leak can produce: the SDK's own contexts, ids and timestamps hold short digit runs by chance.
        text.Should().NotContain("1234.56").And.NotContain("1,234").And.NotContain("AIBK").And.NotContain("93115212345678").And.NotContain("9311 5212");
    }

    [Fact]
    public async Task A_warning_is_not_reported()
    {
        _logger.Warning("Sync retrying for account {AccountId}", Guid.NewGuid());
        await SentrySdk.FlushAsync(TimeSpan.FromSeconds(5));

        _transport.Events().Should().BeEmpty();
    }

    [Fact]
    public async Task A_captured_exception_is_scrubbed_before_it_is_sent()
    {
        SentrySdk.CaptureException(new HttpRequestException("TrueLayer 500: {\"account_number\":\"31152123\"}"));
        await SentrySdk.FlushAsync(TimeSpan.FromSeconds(5));

        var root = _transport.Events().Single().RootElement;
        root.GetProperty("exception").GetProperty("values")[0].GetProperty("value").GetString()
            .Should().Be("TrueLayer 500: [removed]");
    }

    // Every log line that writes a provider's response body as a property, with a body that provider answers.
    // Serilog quotes the property and escapes the quotes inside it, which is how a body reached the tracker.
    public static TheoryData<LogEventLevel, string, object[], string> BodyCarryingLines => new()
    {
        // AccountDiscoveryService and FinalizeTrueLayerConnectCommand; the body TrueLayer answered for a bank with no cards.
        {
            LogEventLevel.Information,
            "TrueLayer /cards unavailable for connection {ConnectionId}: {Error}",
            [ConnectionId, "TrueLayer API error (501) on /data/v1/cards: {\"error_description\":\"Feature not supported by the provider\",\"error\":\"endpoint_not_supported\",\"error_details\":{}}"],
            "TrueLayer /cards unavailable for connection 0f6c7f1e-52c1-4a1c-9d3e-5a1c7bb0a0aa: \"TrueLayer API error (501) on /data/v1/cards: [removed]"
        },
        // AnthropicLlmClient; the Messages API's error body.
        {
            LogEventLevel.Warning,
            "Anthropic Messages API returned {Status}: {Body}",
            [529, "{\"type\":\"error\",\"error\":{\"type\":\"overloaded_error\",\"message\":\"Overloaded\"}}"],
            "Anthropic Messages API returned 529: \"[removed]"
        },
        // OpenClawAgentConversationService's two lines; OpenClaw's error object.
        {
            LogEventLevel.Warning,
            "OpenClaw API returned {Status}: {Body}",
            [502, "{\"error\":{\"message\":\"internal error\",\"type\":\"api_error\"}}"],
            "OpenClaw API returned 502: \"[removed]"
        },
        {
            LogEventLevel.Warning,
            "OpenClaw stream reported an error: {Error}",
            ["{\"message\":\"internal error\",\"type\":\"api_error\"}"],
            "OpenClaw stream reported an error: \"[removed]"
        },
    };

    [Theory]
    [MemberData(nameof(BodyCarryingLines))]
    public async Task A_provider_body_logged_as_a_property_is_removed_from_its_breadcrumb(
        LogEventLevel level, string template, object[] values, string expected)
    {
        _logger.Write(level, template, values);
        _logger.Error("Sync failed for connection {ConnectionId}", ConnectionId);
        await SentrySdk.FlushAsync(TimeSpan.FromSeconds(5));

        var root = _transport.Events().Should().ContainSingle().Subject.RootElement;
        root.GetProperty("breadcrumbs").EnumerateArray().Select(crumb => crumb.GetProperty("message").GetString())
            .Should().ContainSingle().Which.Should().Be(expected);
    }

    [Fact]
    public async Task The_api_exception_handler_sends_no_provider_body_in_its_event_or_breadcrumb()
    {
        using var loggerFactory = LoggerFactory.Create(logging => logging.AddSerilog(_logger));
        var handler = new ApiExceptionHandler(loggerFactory.CreateLogger<ApiExceptionHandler>());

        // A 4xx answer is logged at Warning (a breadcrumb), a 5xx one at Error (the event).
        await handler.TryHandleAsync(
            new DefaultHttpContext(),
            new MonobankException("MONOBANK_HTTP_ERROR", "Monobank API error (400): {\"errorDescription\":\"Unknown account\"}", 400),
            CancellationToken.None);
        await handler.TryHandleAsync(
            new DefaultHttpContext(),
            new MonobankException("MONOBANK_SERVER_ERROR", "Monobank API error (500): {\"errorDescription\":\"Unknown error\"}", 500),
            CancellationToken.None);
        await SentrySdk.FlushAsync(TimeSpan.FromSeconds(5));

        var json = _transport.Events().Should().ContainSingle().Subject;
        json.RootElement.GetProperty("breadcrumbs").GetArrayLength().Should().Be(1);
        json.RootElement.GetRawText().Should().NotContain("errorDescription").And.NotContain("Unknown account").And.NotContain("Unknown error");
    }

    [Fact]
    public void The_sdks_http_handler_and_failed_request_capture_are_off()
    {
        var options = new SentryOptions();
        ErrorTracker.Apply(options, "finance-sentry-api");

        options.DisableSentryHttpMessageHandler.Should().BeTrue();
        options.CaptureFailedRequests.Should().BeFalse();
    }

    [Fact]
    public async Task Through_the_apis_log_setup_a_lowered_event_stays_a_breadcrumb_and_a_real_error_is_reported()
    {
        var context = new HostBuilderContext(new Dictionary<object, object>()) { Configuration = new ConfigurationBuilder().Build() };
        var logger = new LoggerConfiguration();
        SerilogConfiguration.Configure(
            context, logger, [], logEvent => logEvent.MessageTemplate.Text.StartsWith("Expected", StringComparison.Ordinal) ? LogEventLevel.Warning : null);
        using var apiLogger = logger.CreateLogger();

        apiLogger.Error("Expected failure for {Account}", "IE29AIBK93115212345678");
        apiLogger.Error("Unexpected failure for {Account}", "IE29AIBK93115212345678");
        await SentrySdk.FlushAsync(TimeSpan.FromSeconds(5));

        var root = _transport.Events().Should().ContainSingle().Subject.RootElement;
        root.GetProperty("logentry").GetProperty("formatted").GetString().Should().Be("Unexpected failure for \"[removed]\"");
        // The lowered event is not reported on its own but travels with the real one as a breadcrumb.
        root.GetProperty("breadcrumbs").EnumerateArray().Select(crumb => crumb.GetProperty("message").GetString())
            .Should().ContainSingle(message => message!.StartsWith("Expected failure for", StringComparison.Ordinal))
            .Which.Should().NotContain("AIBK");
    }

    [Fact]
    public async Task The_report_test_verb_sends_one_scrubbed_error_through_the_hosts_logging_and_other_arguments_send_nothing()
    {
        var services = new ServiceCollection()
            .AddSingleton<IHub>(HubAdapter.Instance)
            .AddLogging(logging => logging.AddSerilog(_logger))
            .BuildServiceProvider();

        (await ErrorTracker.TryReportTestAsync(["serve"], services, "finance-sentry-api")).Should().BeFalse();
        _transport.Events().Should().BeEmpty();

        (await ErrorTracker.TryReportTestAsync([ErrorTracker.ReportTestVerb], services, "finance-sentry-api")).Should().BeTrue();

        var json = _transport.Events().Should().ContainSingle().Subject;
        json.RootElement.GetProperty("release").GetString().Should().Be(Commit);
        json.RootElement.GetProperty("level").GetString().Should().Be("error");
        json.RootElement.GetRawText().Should().NotContain("1234.56").And.NotContain("AIBK").And.NotContain("93115212345678");
    }

    public void Dispose()
    {
        _logger.Dispose();
        _sdk.Dispose();
    }

    private sealed class RecordingTransport : ITransport
    {
        private readonly List<string> _envelopes = [];

        // An envelope is newline-delimited JSON; the event is the line that carries its platform.
        public IReadOnlyList<JsonDocument> Events()
        {
            lock (_envelopes)
            {
                return _envelopes
                    .SelectMany(envelope => envelope.Split('\n'))
                    .Where(line => line.StartsWith("{\"", StringComparison.Ordinal) && line.Contains("\"platform\"", StringComparison.Ordinal))
                    .Select(line => JsonDocument.Parse(line))
                    .ToList();
            }
        }

        public async Task SendEnvelopeAsync(Envelope envelope, CancellationToken cancellationToken = default)
        {
            using var stream = new MemoryStream();
            await envelope.SerializeAsync(stream, null, cancellationToken);
            lock (_envelopes)
                _envelopes.Add(System.Text.Encoding.UTF8.GetString(stream.ToArray()));
        }
    }
}
