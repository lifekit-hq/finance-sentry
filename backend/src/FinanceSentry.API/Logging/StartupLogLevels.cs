namespace FinanceSentry.API.Logging;

using FinanceSentry.Infrastructure.Observability;
using Microsoft.AspNetCore.Http;
using Serilog.Events;

/// <summary>
/// Log levels for the two lines every readiness answer writes while the API starts: the <c>hangfire</c> check's
/// Unhealthy result and the 503 request line. Both are expected until the Hangfire server registers, so while
/// <see cref="StartupReadiness.IsStarting"/> they are Information; afterwards they keep their usual Error.
/// </summary>
public static class StartupLogLevels
{
    private const string HealthCheckService = "Microsoft.Extensions.Diagnostics.HealthChecks.DefaultHealthCheckService";

    private const int HealthCheckEnd = 103;

    /// <summary>A rule for <see cref="ExpectedLevelSink"/>: the hangfire check's result while the API starts.</summary>
    public static Func<LogEvent, LogEventLevel?> ExpectedLevel(StartupReadiness startup) => logEvent =>
        logEvent.Exception is null
        && LogEventFields.EventId(logEvent) == HealthCheckEnd
        && LogEventFields.Text(logEvent, "SourceContext") == HealthCheckService
        && LogEventFields.Text(logEvent, "HealthCheckName") == StartupReadiness.HangfireCheck
        && startup.IsStarting
            ? LogEventLevel.Information
            : null;

    /// <summary>
    /// A request-logging level: a readiness 503 while the API starts is Information, and every other request
    /// takes <paramref name="otherwise"/>.
    /// </summary>
    public static Func<HttpContext, double, Exception?, LogEventLevel> RequestLevel(
        StartupReadiness startup, Func<HttpContext, double, Exception?, LogEventLevel> otherwise) =>
        (context, elapsed, exception) =>
            exception is null
            && context.Response.StatusCode == StatusCodes.Status503ServiceUnavailable
            && context.Request.Path.Equals(StartupReadiness.Path, StringComparison.OrdinalIgnoreCase)
            && startup.IsStarting
                ? LogEventLevel.Information
                : otherwise(context, elapsed, exception);
}
