using FinanceSentry.Core.Auth;
using FinanceSentry.Infrastructure.Persistence;
using FinanceSentry.Mcp.Authentication;
using FinanceSentry.Mcp.Middleware;
using FinanceSentry.Modules.Alerts;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FinanceSentry.Mcp;

/// <summary>
/// The Streamable HTTP transport's services and request pipeline. Extracted from <c>Program.cs</c> so tests
/// run the exact endpoints and authentication the host serves. The MCP endpoint requires
/// <see cref="AuthPolicies.RequireMcpAccess"/> (<c>mcp.connect</c> for a personal token, <c>mcp.service</c> for a
/// service token); the platform probes are mapped
/// <see cref="Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute"/>; anything else hits the
/// default-deny fallback policy.
/// </summary>
public static class McpHttpHost
{
    public static void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        McpServiceRegistration.RegisterShared(services, configuration);
        services.AddMcpPlatformEndpoints(configuration);

        // This host's SEC ticker map is its own, held in its memory, so it files its own data-source issues. Only this
        // transport scans: stdio sessions are short-lived and several can run at once under the same name, and two processes
        // filing one subject could each open an issue before GitHub lists the other's.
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
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapMcpPlatformEndpoints();
        app.MapMcp().RequireAuthorization(AuthPolicies.RequireMcpAccess);
    }
}
