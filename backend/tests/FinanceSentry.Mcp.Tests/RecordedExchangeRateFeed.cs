using System.Net;
using System.Text;
using FinanceSentry.Infrastructure.Fx;
using Microsoft.Extensions.DependencyInjection;

namespace FinanceSentry.Mcp.Tests;

/// <summary>
/// open.er-api.com's latest-rates response as it answered on 2026-12-25, for a host a test starts. The MCP host refreshes
/// its rate table when it starts; a test host must neither reach the live feed nor carry whatever rates it serves that day.
/// </summary>
public sealed class RecordedExchangeRateFeed : HttpMessageHandler
{
    public const string LatestUsdUri = "https://open.er-api.com/v6/latest/USD";

    private static readonly string Body = File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "open-er-api-latest-usd-2026-12-25.json"));

    /// <summary>Puts the recorded response behind the host's rate feed client, in place of the network.</summary>
    public static void ServeTo(IServiceCollection services) =>
        services.AddHttpClient<IExchangeRateProvider, OpenErApiExchangeRateProvider>()
            .ConfigurePrimaryHttpMessageHandler(() => new RecordedExchangeRateFeed());

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(request.RequestUri?.AbsoluteUri == LatestUsdUri
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Body, Encoding.UTF8, "application/json") }
            : new HttpResponseMessage(HttpStatusCode.NotFound));
}
