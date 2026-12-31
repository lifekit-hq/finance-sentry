using FinanceSentry.Core.Auth;
using FinanceSentry.Infrastructure.ErrorReporting;
using FinanceSentry.Infrastructure.Observability;
using FinanceSentry.Infrastructure.Persistence;
using FinanceSentry.Mcp.Authentication;
using FinanceSentry.Mcp.Middleware;
using FinanceSentry.Modules.Alerts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace FinanceSentry.Mcp;

/// <summary>
/// The Streamable HTTP transport's logs, services and request pipeline. Extracted from <c>Program.cs</c> so tests
/// run the exact logging, endpoints and authentication the host serves. The MCP endpoint requires
/// <see cref="AuthPolicies.RequireMcpAccess"/> (<c>mcp.connect</c> for a personal token, <c>mcp.service</c> for a
/// service token); the platform probes are mapped
/// <see cref="Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute"/>; anything else hits the
/// default-deny fallback policy.
/// </summary>
public static class McpHttpHost
{
    /// <summary>
    /// Logs go to stdout as compact JSON with a trace id, the product-wide shape (platform contract, spec 048),
    /// tagged <c>app=finance-sentry-mcp</c>, and errors go to the error tracker under the same name. An Error logged
    /// with the cancellation of a request whose caller has gone is written at Information
    /// (<see cref="CallerCancellation.ExpectedLevel"/>).
    /// </summary>
    public static void AddLogsAndErrorReporting(WebApplicationBuilder builder)
    {
        builder.Services.AddHttpContextAccessor();
        builder.Host.UseSerilog(SerilogConfiguration.For(
            McpPlatformEndpoints.ServiceName,
            services => CallerCancellation.ExpectedLevel(services.GetRequiredService<IHttpContextAccessor>())));
        builder.WebHost.AddErrorReporting(McpPlatformEndpoints.ServiceName);
    }

    public static void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        McpServiceRegistration.RegisterShared(services, configuration);
        services.AddMcpPlatformEndpoints(configuration);

        // This host's SEC ticker map is its own, held in its memory, so it reports its own data-source failures. Only this
        // transport scans: stdio sessions are short-lived and several can run at once under the same name, and each would
        // report the same moment again.
        services.AddDataSourceIssueScanner(McpPlatformEndpoints.ServiceName);

        // After RegisterShared, whose modules register the contexts it warms. This host runs no migrations at start-up,
        // so without it the first call after a restart that reads a context builds that context's model. /ready reports it.
        services.AddDbContextWarmup(McpPlatformEndpoints.ReadyTag);

        // After RegisterShared: Identity (Auth module) registers its cookie scheme as the default; this host
        // authenticates with JwtBearer (aud=mcp).
        services.AddMcpAuthentication();

        services
            .AddMcpServer()
            // Stateless: each tool-call POST is handled inline within its HTTP request, so the
            // authenticated HttpContext (and thus per-request identity) flows to the tool. With
            // stateful sessions the tool runs on a background loop where HttpContext is null.
            .WithHttpTransport(o => o.Stateless = true)
            // Honors [Authorize]/[AllowAnonymous] on tools, prompts and resources.
            .AddAuthorizationFilters()
            .WithFinanceSentryTools(McpServiceRegistration.McpAssembly);
    }

    public static void UsePipeline(WebApplication app)
    {
        // First, inside the request log Program.cs puts around this pipeline and the error tracker's middleware
        // around that: both see a request its caller abandoned end as a 499, not as an exception.
        app.UseCallerCancellation();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapMcpPlatformEndpoints();
        app.MapMcp().RequireAuthorization(AuthPolicies.RequireMcpAccess);
    }
}
