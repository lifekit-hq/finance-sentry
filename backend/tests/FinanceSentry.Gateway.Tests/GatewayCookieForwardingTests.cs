namespace FinanceSentry.Gateway.Tests;

using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Net.Http.Headers;
using Xunit;

/// <summary>
/// Source: the production defect where every page answered nginx's 400 "Request Header Or Cookie Too Large" while the
/// API kept answering. Browsers send a host name's cookies to every port on it, so the app's requests carry the sign-in
/// cookies of every other app served on the same host name. The frontend nginx rejects a header line over 8 KB (its
/// default <c>large_client_header_buffers 4 8k</c>) and reads no cookie, so the gateway sends it none; the API still
/// receives the session cookie it reads. A loopback server stands in for both upstreams and answers with the Cookie
/// header it received.
/// </summary>
public sealed class GatewayCookieForwardingTests(
    GatewayEndpointContractTests.GatewayFactory factory,
    GatewayCookieForwardingTests.EchoUpstream upstream)
    : IClassFixture<GatewayEndpointContractTests.GatewayFactory>, IClassFixture<GatewayCookieForwardingTests.EchoUpstream>
{
    /// <summary>
    /// A shared host's cookie jar: this app's three session cookies beside the default-named cookies of a sign-in gate
    /// (oauth2-proxy), an ASP.NET Core app keeping its tokens in a chunked auth cookie, an OIDC provider, Grafana and a
    /// Django app. Each value is a stand-in of that cookie's usual length, since the real ones are credentials; together
    /// they come to about 9.3 KB.
    /// </summary>
    private static readonly string SharedHostCookieJar = string.Join("; ",
        Cookie("__Host-fs_access_token", 420),
        Cookie("__Host-fs_refresh_token", 88),
        Cookie("__Host-fs_oidc_id_token", 900),
        Cookie("_oauth2_proxy", 1800),
        Cookie("_oauth2_proxy_csrf", 352),
        Cookie(".AspNetCore.Cookies", 4050),
        Cookie(".AspNetCore.CookiesC1", 1200),
        Cookie("_session", 21),
        Cookie("_session.sig", 27),
        Cookie("_interaction", 21),
        Cookie("_interaction.sig", 27),
        Cookie("grafana_session", 32),
        Cookie("sessionid", 32),
        Cookie("csrftoken", 64));

    [Theory]
    [InlineData("/dashboard")]
    [InlineData("/ngsw.json")]
    [InlineData("/healthz")]
    [InlineData("/readyz")]
    public async Task FrontendRoute_WithSharedHostCookieJar_ForwardsNoCookie(string path)
    {
        var (status, cookieSeenUpstream) = await GetThroughGatewayAsync(path);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(string.Empty, cookieSeenUpstream);
    }

    [Fact]
    public async Task ApiRoute_WithSharedHostCookieJar_ForwardsTheCookieUnchanged()
    {
        var (status, cookieSeenUpstream) = await GetThroughGatewayAsync("/api/v1/auth/me");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(SharedHostCookieJar, cookieSeenUpstream);
    }

    private async Task<(HttpStatusCode Status, string CookieSeenUpstream)> GetThroughGatewayAsync(string path)
    {
        await using var gateway = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ReverseProxy:Clusters:frontend:Destinations:frontend-1:Address"] = upstream.Address,
                ["ReverseProxy:Clusters:api:Destinations:api-1:Address"] = upstream.Address,
            })));
        using var client = gateway.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation(HeaderNames.Cookie, SharedHostCookieJar);

        using var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static string Cookie(string name, int valueLength) => $"{name}={new string('x', valueLength)}";

    /// <summary>A loopback HTTP server that answers every request with the Cookie header it received (empty when none).</summary>
    public sealed class EchoUpstream : IAsyncLifetime
    {
        private WebApplication? _app;

        public string Address { get; private set; } = string.Empty;

        public async Task InitializeAsync()
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            _app = builder.Build();
            _app.Run(context => context.Response.WriteAsync(context.Request.Headers.Cookie.ToString()));
            await _app.StartAsync();
            Address = _app.Urls.Single() + "/";
        }

        public async Task DisposeAsync()
        {
            if (_app is not null)
                await _app.DisposeAsync();
        }
    }
}
