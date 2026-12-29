namespace FinanceSentry.Infrastructure.ErrorReporting;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sentry;
using Sentry.AspNetCore;
using Sentry.Serilog;
using Serilog.Events;

/// <summary>
/// One setup of the error tracker's SDK for every service of this product (the api, the MCP server and the
/// gateway): unhandled exceptions, Serilog events at Error and above, and Information events as breadcrumbs. An
/// exception an exception handler caught is reported only through that handler's log line.
/// With no <c>Sentry:Dsn</c> the SDK stays off. <c>Sentry:Release</c> is the deployed commit and
/// <c>Sentry:Environment</c> is production; the deploy's environment sets all three.
/// </summary>
public static class ErrorTracker
{
    /// <summary>Starts the SDK and its ASP.NET Core middleware under <paramref name="service"/>'s name.</summary>
    public static IWebHostBuilder AddErrorReporting(this IWebHostBuilder host, string service)
        => host.UseSentry((SentryAspNetCoreOptions options) => Apply(options, service));

    /// <summary>
    /// Starts the SDK now. The host would start it with its hosted services, after migrations and one-off commands
    /// have run; resolving the hub here reports a failure in those too.
    /// </summary>
    public static void Start(IServiceProvider services) => services.GetRequiredService<IHub>();

    /// <summary>The one-shot verb that sends a deliberate test error, e.g. <c>dotnet FinanceSentry.API.dll report-test</c>.</summary>
    public const string ReportTestVerb = "report-test";

    /// <summary>
    /// Handles <see cref="ReportTestVerb"/>: starts the SDK, logs one Error carrying a fake amount and IBAN through the
    /// host's own logging (so the real sink, scrubber and release apply) and flushes before returning true, so the
    /// caller exits without serving. Returns false for any other arguments.
    /// </summary>
    public static async Task<bool> TryReportTestAsync(string[] args, IServiceProvider services, string service)
    {
        if (args.Length == 0 || args[0] != ReportTestVerb)
            return false;

        Start(services);
        services.GetRequiredService<ILoggerFactory>().CreateLogger(service)
            .LogError("Deliberate test error from {Service}: balance {Balance} for {Iban}", service, 1234.56m, "IE29AIBK93115212345678");
        await SentrySdk.FlushAsync(TimeSpan.FromSeconds(10));
        return true;
    }

    /// <summary>The options every service shares; the DSN and release are read from the <c>Sentry</c> config section.</summary>
    public static void Apply(SentryOptions options, string service)
    {
        // The SDK throws at start when no DSN is configured at all; an empty one turns it off.
        options.Dsn ??= string.Empty;
        options.SendDefaultPii = false;
        // Sentry's HttpClient handler would add trace headers to every outgoing call, provider calls included.
        options.DisableSentryHttpMessageHandler = true;
        options.CaptureFailedRequests = false;
        options.ServerName = service;
        options.DefaultTags["service"] = service;
        options.AttachStacktrace = true;
        options.SetBeforeSend((evt, _) => CaughtByExceptionHandler(evt) ? null : ErrorScrubber.Scrub(evt));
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

    // The mechanism the SDK's ASP.NET Core middleware gives an exception that an exception handler caught.
    private const string ExceptionHandlerMechanism = "IExceptionHandlerFeature";

    /// <summary>
    /// True for the middleware's own report of an exception an exception handler caught. The middleware reports
    /// it whatever status the handler answered, a 401 included, so the handler's log level decides instead: the
    /// api's handler logs what it answers with a 5xx at Error with the exception, which the Serilog sink has
    /// already reported (the SDK then drops the middleware's copy of the same exception), and a 4xx at Warning.
    /// </summary>
    private static bool CaughtByExceptionHandler(SentryEvent evt)
        => evt.SentryExceptions?.Any(exception => exception.Mechanism?.Type == ExceptionHandlerMechanism) == true;
}
