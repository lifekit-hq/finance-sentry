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
using Polly.Timeout;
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

    // The URL the catalyst scanner's EDGAR full-text search asks for 8-K filings under one item.
    private const string EdgarFullTextSearch =
        "https://efts.sec.gov/LATEST/search-index?q=%22Item%201.01%22&forms=8-K&dateRange=custom&startdt=2026-12-30&enddt=2026-12-31&from=0&size=100";

    private static (HttpClient Client, ScriptedHandler Handler, RecordingTimeProvider Time) Build(
        Func<int, HttpResponseMessage> respond,
        int maxRetries = ProviderHttpResilience.DefaultMaxRetries,
        RecordingLoggerProvider? log = null)
        => Build(new ScriptedHandler(respond), maxRetries, log);

    private static (HttpClient Client, ScriptedHandler Handler, RecordingTimeProvider Time) Build(
        ScriptedHandler handler,
        int maxRetries = ProviderHttpResilience.DefaultMaxRetries,
        RecordingLoggerProvider? log = null)
    {
        var time = new RecordingTimeProvider();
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

    [Fact]
    public async Task Get_RetriesATransientStatusOnTheFakeClock()
    {
        var (client, handler, time) = Build(call => Status(call == 1 ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK));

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

    // The error tracker reported Polly's line for the last of three HTTP 500 answers from SEC EDGAR's full-text search
    // as an Error, though the catalyst scanner it returned to logged a Warning and fell back to the submissions feed.
    // The caller decides whether a provider failure is an error; the pipeline's own record of the give-up stays.
    [Fact]
    public async Task Get_GivingUpOnATransientStatus_LeavesTheErrorToTheCaller()
    {
        var log = new RecordingLoggerProvider();
        var (client, handler, time) = Build(_ => Status(HttpStatusCode.InternalServerError), log: log);

        using var response = await time.RunAsync(client.GetAsync(EdgarFullTextSearch), IsRetryWait);

        using var scope = new AssertionScope();
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        handler.Calls.Should().Be(3);
        log.Entries.Should().NotContain(entry => entry.Level >= LogLevel.Error);
        log.Entries.Should().ContainSingle(entry => entry.Event == "ExecutionAttempt" && Equals(entry.Properties.GetValueOrDefault("Attempt"), 2))
            .Which.Level.Should().Be(LogLevel.Warning);
    }

    // The error tracker reported Polly's timeout of the agent wake call (no retries, a 10 s timeout) as an Error, though
    // the wake dispatcher it threw to logged a Warning and counted the wake as failed.
    [Fact]
    public async Task Post_TimingOut_LeavesTheErrorToTheCaller()
    {
        var log = new RecordingLoggerProvider();
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hangs = new ScriptedHandler(async (_, cancellationToken) =>
        {
            sent.TrySetResult();
            await Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, cancellationToken);
            return Status(HttpStatusCode.OK);
        });
        var (client, _, time) = Build(hangs, maxRetries: 0, log: log);

        var call = client.PostAsync("https://agent.test/hooks/wake", new StringContent("{}"));
        // The attempt's timeout is armed before the request reaches the handler. Polly arms it by changing a timer
        // the clock created with no due time, so RecordingTimeProvider.RunAsync never sees it; advancing the clock
        // by the attempt timeout fires it, and the total timeout, a second later, stays armed.
        await sent.Task;
        time.Advance(Timeout);
        var act = () => call;

        using var scope = new AssertionScope();
        await act.Should().ThrowAsync<TimeoutRejectedException>();
        log.Entries.Should().NotContain(entry => entry.Level >= LogLevel.Error);
        log.Entries.Should().ContainSingle(entry => entry.Category == "Polly" && Equals(entry.Properties.GetValueOrDefault("EventName"), "OnTimeout"))
            .Which.Level.Should().Be(LogLevel.Warning);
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

    private sealed class ScriptedHandler(Func<int, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public ScriptedHandler(Func<int, HttpResponseMessage> respond)
            : this((call, _) => Task.FromResult(respond(call)))
        {
        }

        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            respond(++Calls, cancellationToken);
    }
}
