namespace FinanceSentry.Tests.Integration.Observability;

using System.Collections.Concurrent;
using System.Net;
using FinanceSentry.API.Logging;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;
using Xunit;

/// <summary>
/// The ask to quiet the startup Errors a fresh boot logs. The API's ordinary startup on an empty database reads
/// each module's migrations history before the table exists, and a readiness answer before the Hangfire server
/// registers is a 503 with the <c>hangfire</c> check Unhealthy; each used to log at Error. Here they log at
/// Information and the boot logs nothing at Error. The Testing host runs no Hangfire server, so its readiness
/// answer is the unready answer a production start gives until the server registers.
/// <para>
/// Requires Docker (<see cref="DockerRequiredFactAttribute"/> skips otherwise; CI has it). The API's full
/// migrations run here, so the class shares <see cref="PostgresClusterStateCollection"/>.
/// </para>
/// </summary>
[Trait("Category", "Integration")]
[Collection(PostgresClusterStateCollection.Name)]
public sealed class FreshDatabaseStartupLogTests : IAsyncLifetime
{
    private TestDatabase? _database;

    public async Task InitializeAsync() =>
        _database = await PostgresServer.Postgres14.CreateDatabaseAsync(resetsClusterRoles: true);

    public async Task DisposeAsync()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    [DockerRequiredFact]
    public async Task A_fresh_database_boot_and_an_unready_answer_log_nothing_at_error()
    {
        var sink = new CapturingSink();
        await using var factory = new StartupLogApiFactory(_database!.ConnectionString, sink);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(StartupReadiness.Path);
        var requestLine = await sink.ReadinessRequestLine.WaitAsync(TimeSpan.FromSeconds(30));

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        sink.Events.Where(e => e.Level >= LogEventLevel.Error).Select(e => e.RenderMessage())
            .Should().BeEmpty();

        var historyReads = sink.Events.Where(e => e.MessageTemplate.Text.StartsWith("Failed executing DbCommand"))
            .ToList();
        historyReads.Should().NotBeEmpty("no module's migrations history table exists before its first migration");
        historyReads.Should().OnlyContain(e => e.Level == LogEventLevel.Information);
        sink.Events.Should().ContainSingle(e => e.Properties.ContainsKey("HealthCheckName"))
            .Which.Should().Match<LogEvent>(e =>
                e.Properties["HealthCheckName"].ToString() == "\"hangfire\"" && e.Level == LogEventLevel.Information);
        requestLine.Level.Should().Be(LogEventLevel.Information);
    }

    private sealed class CapturingSink : ILogEventSink
    {
        private readonly TaskCompletionSource<LogEvent> _readinessRequestLine =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ConcurrentQueue<LogEvent> Events { get; } = new();

        /// <summary>The request line is written after the response, so the test waits for it.</summary>
        public Task<LogEvent> ReadinessRequestLine => _readinessRequestLine.Task;

        public void Emit(LogEvent logEvent)
        {
            Events.Enqueue(logEvent);
            if (logEvent.Properties.ContainsKey("StatusCode")
                && logEvent.Properties.TryGetValue("RequestPath", out var path)
                && path.ToString() == $"\"{StartupReadiness.Path}\"")
            {
                _readinessRequestLine.TrySetResult(logEvent);
            }
        }
    }

    private sealed class StartupLogApiFactory(string connectionString, CapturingSink sink) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<ILogEventSink>(sink);
                // Serilog's own factory logs through the process-wide logger, which a host booting in a parallel
                // test replaces; this factory keeps every event of this host in this host's logger.
                services.AddSingleton<ILoggerFactory>(provider =>
                    new SerilogLoggerFactory(provider.GetRequiredService<Serilog.ILogger>()));
            });

            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", connectionString);
            builder.UseSetting("Deduplication:MasterKeyBase64",
                "dGVzdC1vbmx5LWtleS1ub3QtdGhlLWxlYWtlZC1vbmU=");
            builder.UseSetting("Encryption:CurrentKeyVersion", "1");
            builder.UseSetting("Encryption:Keys:1",
                "dGVzdC1vbmx5LWtleS1ub3QtdGhlLWxlYWtlZC1vbmU=");
            builder.UseSetting("Jwt:Secret",
                "test-jwt-secret-key-for-integration-tests-minimum-32-chars");
            builder.UseSetting("Jwt:ExpiryMinutes", "60");
        }
    }
}
