namespace FinanceSentry.Tests.Unit.Http;

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using FinanceSentry.Infrastructure.Http;
using FluentAssertions;
using FluentAssertions.Execution;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Xunit;

/// <summary>The shared provider pipeline, built the way the modules register it (DI, on a fake clock).</summary>
public class ProviderHttpResilienceTests
{
    private const string ClientName = "provider";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LongestBackoff = TimeSpan.FromSeconds(10);

    private static bool IsRetryWait(TimeSpan due) => due < LongestBackoff;

    // TrueLayer's answer (its documented error shape) to GET /data/v1/cards for a bank that offers no cards. The error
    // tracker reported it from production as an Error the pipeline logged after retrying it; it is permanent.
    private const string TrueLayerEndpointNotSupported =
        """{"error_description":"Feature not supported by the provider","error":"endpoint_not_supported","error_details":{}}""";

    private static (HttpClient Client, ScriptedHandler Handler, RecordingTimeProvider Time) Build(
        Func<int, HttpResponseMessage> respond,
        int maxRetries = ProviderHttpResilience.DefaultMaxRetries,
        RecordingLoggerProvider? log = null)
    {
        var time = new RecordingTimeProvider();
        var handler = new ScriptedHandler(respond);
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(time);
        if (log is not null)
            services.AddLogging(b => b.AddProvider(log));
        services.AddHttpClient(ClientName, c => c.Timeout = Timeout)
            .AddProviderResilience(Timeout, maxRetries)
            .ConfigurePrimaryHttpMessageHandler(() => handler);
        var factory = services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>();
        return (factory.CreateClient(ClientName), handler, time);
    }

    private static HttpResponseMessage Status(HttpStatusCode status) => new(status);

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task Get_RetriesATransientStatusOnTheFakeClock(HttpStatusCode transient)
    {
        var (client, handler, time) = Build(call => Status(call == 1 ? transient : HttpStatusCode.OK));

        using var response = await time.RunAsync(client.GetAsync("https://provider.test/x"), IsRetryWait);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        handler.Calls.Should().Be(2);
        time.Waits.Should().ContainSingle("the backoff ran on the injected TimeProvider, not the wall clock");
    }

    [Fact]
    public async Task Get_HonoursRetryAfter()
    {
        var retryAfter = TimeSpan.FromSeconds(7);
        var (client, handler, time) = Build(call =>
        {
            var response = Status(call == 1 ? HttpStatusCode.TooManyRequests : HttpStatusCode.OK);
            if (call == 1)
                response.Headers.RetryAfter = new RetryConditionHeaderValue(retryAfter);
            return response;
        });

        using var response = await time.RunAsync(client.GetAsync("https://provider.test/x"), IsRetryWait);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        handler.Calls.Should().Be(2);
        time.Waits.Should().Equal(retryAfter);
    }

    [Fact]
    public async Task Get_ReturnsThe429WithoutWaitingWhenRetryAfterOutlastsTheBudget()
    {
        var (client, handler, time) = Build(_ =>
        {
            var response = Status(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(Timeout);
            return response;
        });

        using var response = await client.GetAsync("https://provider.test/x");

        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        handler.Calls.Should().Be(1);
        time.Waits.Should().BeEmpty();
    }

    [Fact]
    public async Task Get_GivesUpAfterTheConfiguredRetries()
    {
        var (client, handler, time) = Build(_ => Status(HttpStatusCode.BadGateway));

        using var response = await time.RunAsync(client.GetAsync("https://provider.test/x"), IsRetryWait);

        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
        handler.Calls.Should().Be(1 + ProviderHttpResilience.DefaultMaxRetries);
    }

    [Fact]
    public async Task Get_DoesNotRetryAPermanentStatus()
    {
        var (client, handler, _) = Build(_ => Status(HttpStatusCode.NotFound));

        using var response = await client.GetAsync("https://provider.test/x");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        handler.Calls.Should().Be(1);
    }

    [Fact]
    public async Task Get_SendsANotImplementedOnce_AndLogsNoError()
    {
        var log = new RecordingLoggerProvider();
        var (client, handler, time) = Build(
            _ => new HttpResponseMessage(HttpStatusCode.NotImplemented)
            {
                Content = new StringContent(TrueLayerEndpointNotSupported, Encoding.UTF8, "application/json"),
            },
            log: log);

        using var response = await time.RunAsync(client.GetAsync("https://provider.test/data/v1/cards"), IsRetryWait);

        using var scope = new AssertionScope();
        response.StatusCode.Should().Be(HttpStatusCode.NotImplemented);
        handler.Calls.Should().Be(1);
        log.Entries.Should().NotContain(entry => entry.Level >= LogLevel.Error);
    }

    // No retries, so every call is one attempt inside the breaker's sampling window: a breaker counting the 501s
    // would open at its minimum throughput and refuse the next call.
    [Fact]
    public async Task Get_NotImplementedAnswersDoNotOpenTheCircuit()
    {
        var throughput = new HttpCircuitBreakerStrategyOptions().MinimumThroughput;
        var (client, handler, _) = Build(_ => Status(HttpStatusCode.NotImplemented), maxRetries: 0);

        for (var call = 0; call <= throughput; call++)
        {
            using var response = await client.GetAsync("https://provider.test/data/v1/cards");
            response.StatusCode.Should().Be(HttpStatusCode.NotImplemented);
        }

        handler.Calls.Should().Be(throughput + 1);
    }

    [Fact]
    public async Task Post_IsNeverRetried()
    {
        var (client, handler, _) = Build(_ => Status(HttpStatusCode.ServiceUnavailable));

        using var response = await client.PostAsync("https://provider.test/x", new StringContent("{}"));

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        handler.Calls.Should().Be(1);
    }

    [Fact]
    public async Task ZeroRetries_SendsOnce()
    {
        var (client, handler, _) = Build(_ => Status(HttpStatusCode.ServiceUnavailable), maxRetries: 0);

        using var response = await client.GetAsync("https://provider.test/x");

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        handler.Calls.Should().Be(1);
    }

    private sealed class RecordingLoggerProvider : ILoggerProvider
    {
        private readonly List<(string Category, LogLevel Level)> _entries = [];

        public IReadOnlyList<(string Category, LogLevel Level)> Entries
        {
            get
            {
                lock (_entries)
                    return [.. _entries];
            }
        }

        public ILogger CreateLogger(string categoryName) => new Recorder(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class Recorder(RecordingLoggerProvider owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                lock (owner._entries)
                    owner._entries.Add((category, logLevel));
            }
        }
    }

    private sealed class ScriptedHandler(Func<int, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(++Calls));
    }
}
