namespace FinanceSentry.Infrastructure.ErrorReporting;

using Microsoft.AspNetCore.Hosting;
using Sentry;
using Sentry.AspNetCore;
using Sentry.Serilog;
using Serilog.Events;

/// <summary>
/// One setup of the error tracker's SDK for every service of this product (the api, the MCP server and the
/// gateway): unhandled exceptions, Serilog events at Error and above, and Information events as breadcrumbs.
/// With no <c>Sentry:Dsn</c> the SDK stays off. <c>Sentry:Release</c> is the deployed commit and
/// <c>Sentry:Environment</c> defaults to production; both come from the deploy's environment.
/// </summary>
public static class ErrorTracker
{
    public const string DefaultEnvironment = "production";

    /// <summary>Starts the SDK and its ASP.NET Core middleware under <paramref name="service"/>'s name.</summary>
    public static IWebHostBuilder AddErrorReporting(this IWebHostBuilder host, string service)
        => host.UseSentry((SentryAspNetCoreOptions options) => Apply(options, service));

    /// <summary>The options every service shares; the DSN and release are read from the <c>Sentry</c> config section.</summary>
    public static void Apply(SentryOptions options, string service)
    {
        // The SDK throws at start when no DSN is configured at all; an empty one turns it off.
        options.Dsn ??= string.Empty;
        options.SendDefaultPii = false;
        options.Environment = string.IsNullOrWhiteSpace(options.Environment)
            || string.Equals(options.Environment, "Production", StringComparison.OrdinalIgnoreCase)
            ? DefaultEnvironment
            : options.Environment;
        options.ServerName = service;
        options.DefaultTags["service"] = service;
        options.AttachStacktrace = true;
        options.SetBeforeSend((evt, _) => ErrorScrubber.Scrub(evt));
        options.SetBeforeBreadcrumb((crumb, _) => ErrorScrubber.Scrub(crumb));
    }

    /// <summary>
    /// The Serilog sink's levels. It sets no DSN, so it starts no SDK of its own and sends through the one the host
    /// started with <see cref="AddErrorReporting"/>.
    /// </summary>
    public static void ApplySink(SentrySerilogOptions options)
    {
        options.MinimumEventLevel = LogEventLevel.Error;
        options.MinimumBreadcrumbLevel = LogEventLevel.Information;
    }
}
