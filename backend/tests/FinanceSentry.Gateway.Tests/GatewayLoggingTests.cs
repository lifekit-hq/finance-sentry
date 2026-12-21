namespace FinanceSentry.Gateway.Tests;

using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Serilog.Events;
using Xunit;

/// <summary>
/// The gateway's part of the platform contract's logs item (spec 048): a request carrying a W3C
/// <c>traceparent</c> leaves a log line with its trace id, and successful health probes do not crowd
/// such lines out of the log.
/// </summary>
[Collection(nameof(GatewayLoggingTests))]
public sealed class GatewayLoggingTests
{
    private const string TraceId = "4bf92f3577b34da6a3ce929d0e0e4736";
    private const string TraceParent = $"00-{TraceId}-00f067aa0ba902b7-01";
    private static readonly TimeSpan ProbeDeadline = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task OnlyARequestCarryingATraceparent_IsLogged_WithItsTraceId()
    {
        var sink = new CapturingSink();
        using var factory = new LoggingGatewayFactory(sink, new Dictionary<string, string?>
        {
            ["ReverseProxy:Clusters:api:HealthCheck:Active:Enabled"] = "false",
            ["ReverseProxy:Clusters:frontend:HealthCheck:Active:Enabled"] = "false",
        });
        var client = factory.CreateClient();

        await client.GetStringAsync("/gateway/ready");
        using var traced = new HttpRequestMessage(HttpMethod.Get, "/gateway/health");
        traced.Headers.Add("traceparent", TraceParent);
        (await client.SendAsync(traced)).EnsureSuccessStatusCode();

        var line = Assert.Single(sink.Events, e => e.Properties.ContainsKey("RequestPath"));
        Assert.Equal(TraceId, line.TraceId?.ToHexString());
        Assert.Equal("/gateway/health", Scalar(line, "RequestPath"));
    }

    [Fact]
    public async Task SuccessfulHealthProbes_AreNotLogged_FailedOnesAre()
    {
        await using var upstream = await StartUpstreamAsync();
        var sink = new CapturingSink();
        using var factory = new LoggingGatewayFactory(sink, new Dictionary<string, string?>
        {
            ["ReverseProxy:Clusters:api:Destinations:api-1:Address"] = $"{upstream.Address}/up/",
            ["ReverseProxy:Clusters:api:Destinations:api-2:Address"] = $"{upstream.Address}/down/",
            ["ReverseProxy:Clusters:api:Metadata:ConsecutiveFailuresHealthPolicy.Threshold"] = "1",
            ["ReverseProxy:Clusters:frontend:HealthCheck:Active:Enabled"] = "false",
        });
        factory.CreateClient();

        // YARP marks api-2 unhealthy only after every probe of that round has been reported, so both
        // destinations' completion lines are in the sink by then if they are written at all.
        await sink.Unhealthy.WaitAsync(ProbeDeadline);

        var probes = sink.Events.Where(e => e.Properties.ContainsKey("responseCode")).ToList();
        Assert.NotEmpty(probes);
        Assert.All(probes, e => Assert.Equal(StatusCodes.Status500InternalServerError, Scalar(e, "responseCode")));
        Assert.True(upstream.HealthyProbed);
    }

    private static object? Scalar(LogEvent logEvent, string property) =>
        Assert.IsType<ScalarValue>(logEvent.Properties[property]).Value;

    private static async Task<Upstream> StartUpstreamAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        var upstream = new Upstream(app);
        app.MapGet("/up/api/v1/health", () =>
        {
            upstream.HealthyProbed = true;
            return Results.Ok();
        });
        app.MapGet("/down/api/v1/health", () => Results.StatusCode(StatusCodes.Status500InternalServerError));
        await app.StartAsync();
        return upstream;
    }

    private sealed class Upstream(WebApplication app) : IAsyncDisposable
    {
        public bool HealthyProbed { get; set; }

        public string Address => app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.Single();

        public ValueTask DisposeAsync() => app.DisposeAsync();
    }

    private sealed class CapturingSink : ILogEventSink
    {
        private readonly TaskCompletionSource _unhealthy = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ConcurrentQueue<LogEvent> Events { get; } = new();

        public Task Unhealthy => _unhealthy.Task;

        public void Emit(LogEvent logEvent)
        {
            Events.Enqueue(logEvent);
            if (logEvent.Level == LogEventLevel.Warning && logEvent.MessageTemplate.Text.Contains("'Unhealthy'"))
            {
                _unhealthy.TrySetResult();
            }
        }
    }

    private sealed class LoggingGatewayFactory(CapturingSink sink, Dictionary<string, string?> settings)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Observability:Otlp:Endpoint", string.Empty);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
            builder.ConfigureServices(services => services.AddSingleton<ILogEventSink>(sink));
        }
    }
}

/// <summary>Request logging writes through Serilog's process-wide logger, so these hosts boot alone.</summary>
[CollectionDefinition(nameof(GatewayLoggingTests), DisableParallelization = true)]
public sealed class GatewayLoggingCollection;
