namespace FinanceSentry.Tests.Unit.ErrorReporting;

using System.Net;
using FinanceSentry.API.Errors;
using FinanceSentry.Infrastructure.ErrorReporting;
using FinanceSentry.Infrastructure.Observability;
using FinanceSentry.Modules.Auth.Domain.Exceptions;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sentry;
using Sentry.AspNetCore;
using Serilog;
using Xunit;

/// <summary>
/// The ask: the api reports to the tracker only the exceptions <see cref="ApiExceptionHandler"/> answers with a 5xx,
/// the ones it logs at Error. A domain exception it answers with a 4xx is not reported, such as the 401 for the
/// signed-out <c>GET /api/v1/auth/me</c> that each deploy's smoke and each signed-out visit makes, which the tracker
/// showed with the mechanism <c>IExceptionHandlerFeature</c>. The requests go through a host with the api's own
/// tracker, log and error-handling setup, and the SDK sends to a transport that keeps what would be sent.
/// </summary>
[Collection(SentryCollection.Name)]
public sealed class ApiExceptionReportingTests
{
    private const string Dsn = "http://0123456789abcdef0123456789abcdef@bugsink.invalid:8000/1";
    private const string MePath = "/api/v1/auth/me";
    private const string SyncPath = "/api/v1/accounts/sync";
    private readonly RecordingTransport _transport = new();

    [Fact]
    public async Task Of_a_401_and_a_500_only_the_500_is_reported_once_as_the_handlers_error_log()
    {
        await using var api = await StartApiAsync();

        var (meStatus, meBody) = await GetAsync(api, MePath);
        var (syncStatus, syncBody) = await GetAsync(api, SyncPath);

        meStatus.Should().Be(HttpStatusCode.Unauthorized);
        meBody.Should().Contain("INVALID_REFRESH_TOKEN");
        syncStatus.Should().Be(HttpStatusCode.InternalServerError);
        syncBody.Should().Contain("INTERNAL_ERROR");
        var root = _transport.Events().Should().ContainSingle().Subject.RootElement;
        root.GetProperty("level").GetString().Should().Be("error");
        root.GetProperty("logentry").GetProperty("message").GetString().Should().Be("Unhandled exception [{ErrorCode}]: {Message}");
        root.GetProperty("exception").GetProperty("values")[0].GetProperty("type").GetString()
            .Should().Be("System.InvalidOperationException");
    }

    private async Task<WebApplication> StartApiAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Sentry:Dsn"] = Dsn });
        // As FinanceSentry.API's Program.cs sets them up; the static logger is left to the other hosts in this process.
        builder.Host.UseSerilog(
            (context, _, configuration) => SerilogConfiguration.Configure(context, configuration, [], logEvent => null),
            preserveStaticLogger: true);
        builder.WebHost.AddErrorReporting("finance-sentry-api");
        builder.Services.PostConfigure<SentryAspNetCoreOptions>(options => options.Transport = _transport);
        builder.Services.AddApiErrorHandling();

        var app = builder.Build();
        ErrorTracker.Start(app.Services);
        app.UseExceptionHandler();
        // As AuthController.Me throws it when the request carries no session cookie.
        app.MapGet(MePath, _ => throw new InvalidRefreshTokenException("No session found."));
        app.MapGet(SyncPath, _ => throw new InvalidOperationException("Sync cursor moved backwards"));
        await app.StartAsync();
        return app;
    }

    private static async Task<(HttpStatusCode Status, string Body)> GetAsync(WebApplication api, string path)
    {
        using var client = api.GetTestClient();
        using var response = await client.GetAsync(path);
        // The body ends only once the whole pipeline has returned, the tracker middleware's capture after it included.
        var body = await response.Content.ReadAsStringAsync();
        await api.Services.GetRequiredService<IHub>().FlushAsync(TimeSpan.FromSeconds(5));
        return (response.StatusCode, body);
    }
}
