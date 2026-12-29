namespace FinanceSentry.Gateway.Tests;

using FinanceSentry.Gateway;
using Microsoft.Extensions.Configuration;
using Xunit;

/// <summary>
/// Every gateway response carries the security headers from <c>Gateway:SecurityHeaders</c> (its own
/// endpoints, proxied responses and rejections).
/// </summary>
public sealed class GatewaySecurityHeadersTests(GatewayEndpointContractTests.GatewayFactory factory)
    : IClassFixture<GatewayEndpointContractTests.GatewayFactory>
{
    private static readonly string[] RequiredHeaders =
    [
        "Content-Security-Policy",
        "X-Content-Type-Options",
        "X-Frame-Options",
        "Referrer-Policy",
        "Permissions-Policy",
    ];

    [Fact]
    public void Policy_ForbidsFramingTheApp()
    {
        var config = new ConfigurationBuilder().AddJsonFile("appsettings.json", optional: false).Build();
        var headers = GatewaySecurityHeaders.FromConfig(config);

        Assert.Contains("frame-ancestors 'none'", headers["Content-Security-Policy"]);
        Assert.Equal("DENY", headers["X-Frame-Options"]);
        Assert.Equal("nosniff", headers["X-Content-Type-Options"]);
        Assert.Equal("strict-origin-when-cross-origin", headers["Referrer-Policy"]);
    }

    // The Angular service worker fetches every cross-origin logo itself, and that fetch is checked
    // against connect-src, not img-src: each host img-src admits must be in connect-src too.
    [Fact]
    public void Policy_LetsTheServiceWorkerConnectToEveryImageHost()
    {
        var config = new ConfigurationBuilder().AddJsonFile("appsettings.json", optional: false).Build();
        var csp = GatewaySecurityHeaders.FromConfig(config)["Content-Security-Policy"];

        var imageHosts = RemoteSources(csp, "img-src");
        var connectHosts = RemoteSources(csp, "connect-src");

        Assert.NotEmpty(imageHosts);
        Assert.All(imageHosts, host => Assert.Contains(host, connectHosts));
    }

    // The browser reporter sends to the tracker's own origin, which only the deploy knows: an https DSN adds that
    // origin to connect-src; without a DSN, or with a plain-http one, the policy is the configured one.
    [Fact]
    public void Policy_AddsTheBrowserReportersHttpsTrackerOriginAndNothingElse()
    {
        var configured = new ConfigurationBuilder().AddJsonFile("appsettings.json", optional: false).Build();
        var configuredPolicy = configured["Gateway:SecurityHeaders:Content-Security-Policy"];

        var https = WithDsn(configured, "https://0123456789abcdef0123456789abcdef@tracker.example:18898/4");
        var connect = RemoteSourcesWithSelf(GatewaySecurityHeaders.FromConfig(https)["Content-Security-Policy"], "connect-src");
        Assert.Contains("https://tracker.example:18898", connect);
        Assert.DoesNotContain(connect, source => source.Contains('@') || source.Contains("0123456789abcdef"));

        Assert.Equal(configuredPolicy, GatewaySecurityHeaders.FromConfig(configured)["Content-Security-Policy"]);
        var http = WithDsn(configured, "http://0123456789abcdef0123456789abcdef@tracker.example:18898/4");
        Assert.Equal(configuredPolicy, GatewaySecurityHeaders.FromConfig(http)["Content-Security-Policy"]);
    }

    private static IConfiguration WithDsn(IConfiguration configured, string dsn)
        => new ConfigurationBuilder()
            .AddInMemoryCollection(configured.AsEnumerable().Append(new("Gateway:ErrorReporterDsn", dsn)))
            .Build();

    private static string[] RemoteSourcesWithSelf(string csp, string directive)
        => csp.Split(';', StringSplitOptions.TrimEntries)
            .Select(part => part.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Single(parts => parts[0] == directive)
            .Skip(1)
            .ToArray();

    private static string[] RemoteSources(string csp, string directive)
        => csp.Split(';', StringSplitOptions.TrimEntries)
            .Select(part => part.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Single(parts => parts[0] == directive)
            .Where(source => source.StartsWith("https://", StringComparison.Ordinal))
            .ToArray();

    [Theory]
    [InlineData("/gateway/health")]           // the gateway's own endpoint
    [InlineData("/metrics")]
    [InlineData("/api/v1/accounts")]          // proxied (upstream unreachable in the test)
    [InlineData("/dashboard")]
    public async Task EveryResponse_CarriesTheSecurityHeaders(string path)
    {
        var response = await factory.CreateClient().GetAsync(path);

        foreach (var header in RequiredHeaders)
            Assert.True(response.Headers.Contains(header), $"{path} lacks {header} ({(int)response.StatusCode}).");
    }
}
