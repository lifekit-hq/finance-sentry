using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using FinanceSentry.Core.Auth;
using FinanceSentry.Infrastructure.ErrorReporting;
using FinanceSentry.Modules.Auth.Application.Interfaces;
using FinanceSentry.Modules.Auth.Domain.Entities;
using FinanceSentry.Tests.Unit.ErrorReporting;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sentry.AspNetCore;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace FinanceSentry.Mcp.Tests;

/// <summary>
/// The ask, from the error tracker's report of an <see cref="OperationCanceledException"/> on <c>POST /</c> while the MCP
/// endpoint read a request body during OpenClaw's redeploy: a caller that hangs up before its answer is not an error of
/// this host. Its request is logged at Information as a 499 and nothing reaches the tracker. The host's logs show the
/// same hang-up surfacing in the body read and inside JwtBearer, while a service token's check was still waiting on the
/// database. The host serves on Kestrel with the logging and tracker setup Program.cs gives it; the caller is a socket
/// that sends part of a request and closes, as a restarting OpenClaw does; the tracker's SDK sends to a transport that
/// keeps what would be sent. The caller closes only once the host is inside the request: a close Kestrel reads before
/// it starts the request ends the connection with no request at all.
/// </summary>
[Collection(nameof(CallerHangUpReportingTests))]
public sealed class CallerHangUpReportingTests : IAsyncLifetime
{
    private const string Dsn = "http://0123456789abcdef0123456789abcdef@bugsink.invalid:8000/1";
    private const string RequestLogger = "Serilog.AspNetCore.RequestLoggingMiddleware";
    private const string JwtBearerLogger = "Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerHandler";
    private const int ClientClosedRequest = 499;
    private const string ListTools = """{"jsonrpc":"2.0","id":1,"method":"tools/list","params":{}}""";
    private static readonly TimeSpan RequestDeadline = TimeSpan.FromSeconds(30);

    private readonly RecordingTransport _transport = new();
    private readonly CapturingSink _log = new();
    private McpHttpHostFixture? _host;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (_host is not null)
            await _host.DisposeAsync();
    }

    [Fact]
    public async Task A_caller_that_hangs_up_while_its_body_arrives_is_a_499_at_information_and_not_reported()
    {
        var busy = new BusyBeforeTheEndpoint();
        var host = await StartAsync(beforeTheEndpoint: busy.Use);
        var user = await host.CreateUserAsync();
        var (token, _) = host.Tokens(tokens => tokens.GenerateMcpAccessToken(user));

        await HangUpMidRequestAsync(host, token, hangUpOnce: busy.Entered);

        ReportedForTheRequest().Should().BeEmpty();
        var line = RequestLine();
        line.Level.Should().Be(LogEventLevel.Information);
        Scalar(line, "StatusCode").Should().Be(ClientClosedRequest);
    }

    [Fact]
    public async Task A_caller_that_hangs_up_while_its_service_token_is_checked_is_a_499_at_information_and_not_reported()
    {
        var store = new UnansweredTokenStore();
        var host = await StartAsync(services: services => services.AddSingleton<IMcpServiceTokenStore>(store));
        var user = await host.CreateUserAsync(AuthRoles.Member, Permissions.McpService);
        var (token, _, _) = host.Tokens(tokens => tokens.GenerateMcpServiceToken(user, lifetimeDays: 1));

        await HangUpMidRequestAsync(host, token, hangUpOnce: store.Asked);

        ReportedForTheRequest().Should().BeEmpty();
        _log.Events.Should().ContainSingle(e => SourceContext(e) == JwtBearerLogger && e.Exception is OperationCanceledException)
            .Which.Level.Should().Be(LogEventLevel.Information);
        var line = RequestLine();
        line.Level.Should().Be(LogEventLevel.Information);
        Scalar(line, "StatusCode").Should().Be(ClientClosedRequest);
    }

    private async Task<McpHttpHostFixture> StartAsync(
        Action<IServiceCollection>? services = null, Action<WebApplication>? beforeTheEndpoint = null)
    {
        _host = new McpHttpHostFixture(
            builder =>
            {
                builder.WebHost.UseUrls("http://127.0.0.1:0");
                builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Sentry:Dsn"] = Dsn });
                McpHttpHost.AddLogsAndErrorReporting(builder);
                builder.Services.PostConfigure<SentryAspNetCoreOptions>(options => options.Transport = _transport);
                builder.Services.AddSingleton<ILogEventSink>(_log);
                services?.Invoke(builder.Services);
            },
            app =>
            {
                // As Program.cs's http branch builds its pipeline.
                ErrorTracker.Start(app.Services);
                app.UseSerilogRequestLogging();
                McpHttpHost.UsePipeline(app);
                // A WebApplication runs middleware added after the endpoints are mapped ahead of the endpoint itself.
                beforeTheEndpoint?.Invoke(app);
            });
        await _host.InitializeAsync();
        return _host;
    }

    /// <summary>
    /// Sends the request line, headers and half the body of a tools/list call, closes the connection once
    /// <paramref name="hangUpOnce"/> completes, and returns once the host has finished the request: by then its request
    /// line is written and the tracker's middleware has captured whatever it captures, which the flush hands to the
    /// transport.
    /// </summary>
    private static async Task HangUpMidRequestAsync(McpHttpHostFixture host, string token, Task hangUpOnce)
    {
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = host.Services.GetRequiredService<DiagnosticListener>()
            .Subscribe(new RequestEndObserver(ended), RequestEndObserver.IsRequestEnd);

        var address = host.Address;
        var head =
            $"POST / HTTP/1.1\r\nHost: {address.Authority}\r\nAuthorization: Bearer {token}\r\n"
            + "Content-Type: application/json\r\nAccept: application/json, text/event-stream\r\n"
            + $"Content-Length: {Encoding.UTF8.GetByteCount(ListTools)}\r\n\r\n";
        using (var caller = new TcpClient())
        {
            await caller.ConnectAsync(address.Host, address.Port);
            await caller.GetStream().WriteAsync(Encoding.UTF8.GetBytes(head + ListTools[..(ListTools.Length / 2)]));
            await hangUpOnce.WaitAsync(RequestDeadline);
        }

        await ended.Task.WaitAsync(RequestDeadline);
        await host.Services.GetRequiredService<IHub>().FlushAsync(TimeSpan.FromSeconds(5));
    }

    /// <summary>The events the tracker would receive for the request: the host's start-up work is not this test's.</summary>
    private IEnumerable<string> ReportedForTheRequest() =>
        _transport.Events()
            .Where(e => e.RootElement.TryGetProperty("request", out var request)
                && request.TryGetProperty("method", out var method) && method.GetString() == "POST")
            .Select(e => e.RootElement.GetRawText());

    private LogEvent RequestLine() =>
        _log.Events.Should().ContainSingle(e => SourceContext(e) == RequestLogger && Scalar(e, "RequestPath") as string == "/")
            .Subject;

    private static string? SourceContext(LogEvent logEvent) => Scalar(logEvent, "SourceContext") as string;

    private static object? Scalar(LogEvent logEvent, string property) =>
        logEvent.Properties.TryGetValue(property, out var value) && value is ScalarValue scalar ? scalar.Value : null;

    private sealed class CapturingSink : ILogEventSink
    {
        private readonly ConcurrentQueue<LogEvent> _events = new();

        public IReadOnlyList<LogEvent> Events => [.. _events];

        public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);
    }

    /// <summary>
    /// The hosting layer's end of a request: <c>EndRequest</c> when the pipeline returned, <c>UnhandledException</c> when
    /// an exception left it.
    /// </summary>
    private sealed class RequestEndObserver(TaskCompletionSource ended) : IObserver<KeyValuePair<string, object?>>
    {
        public static bool IsRequestEnd(string name) =>
            name is "Microsoft.AspNetCore.Hosting.EndRequest" or "Microsoft.AspNetCore.Hosting.UnhandledException";

        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (IsRequestEnd(value.Key))
                ended.TrySetResult();
        }

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }
    }

    /// <summary>
    /// Work the host is still doing ahead of the MCP endpoint when the caller leaves (the reported request ran five
    /// seconds): it goes on once the caller has gone, so the endpoint reads the body of a request already aborted, as
    /// the reported one did.
    /// </summary>
    private sealed class BusyBeforeTheEndpoint
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Entered => _entered.Task;

        public void Use(WebApplication app) => app.Use(async (context, next) =>
        {
            var callerLeft = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using (context.RequestAborted.Register(() => callerLeft.TrySetResult()))
            {
                _entered.TrySetResult();
                await callerLeft.Task;
            }

            await next(context);
        });
    }

    /// <summary>
    /// A token store whose database has not answered yet: its check ends only when its token is cancelled, as the Npgsql
    /// query under <c>IsActiveServiceTokenAsync</c> did in the host's log when the caller left.
    /// </summary>
    private sealed class UnansweredTokenStore : IMcpServiceTokenStore
    {
        private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Asked => _asked.Task;

        public async Task<bool> IsActiveAsync(Guid jti, CancellationToken cancellationToken = default)
        {
            _asked.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return true;
        }

        public Task AddAsync(McpServiceToken token, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> RevokeAsync(Guid jti, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<int> RevokeAllAsync(string userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<McpServiceToken>> ListAsync(string userId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}

/// <summary>Request logging writes through Serilog's process-wide logger and the tracker's SDK has one static hub, so these hosts run alone.</summary>
[CollectionDefinition(nameof(CallerHangUpReportingTests), DisableParallelization = true)]
public sealed class CallerHangUpReportingCollection;
