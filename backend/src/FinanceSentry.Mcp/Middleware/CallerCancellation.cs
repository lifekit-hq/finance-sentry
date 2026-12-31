using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Serilog.Events;

namespace FinanceSentry.Mcp.Middleware;

/// <summary>
/// A request whose caller stopped waiting for the answer, such as OpenClaw restarting mid-call or giving up on a slow
/// one. The host's work for it is cancelled through <see cref="HttpContext.RequestAborted"/>, so what that work throws
/// is the caller leaving, not a fault of this host. The line is ASP.NET Core's own: its exception handler middleware
/// takes an <see cref="OperationCanceledException"/> or <see cref="IOException"/> on an aborted request for the client
/// closing it and answers 499. This host has no exception handler, so it applies that rule itself.
/// </summary>
public static class CallerCancellation
{
    public static bool IsCallerCancellation(HttpContext context, Exception exception) =>
        (exception is OperationCanceledException or IOException) && context.RequestAborted.IsCancellationRequested;

    /// <summary>
    /// Ends a request its caller abandoned with a 499. Left to escape, the cancellation is an unhandled exception: the
    /// request log writes it at Error as a 500, and the error tracker's middleware reports it.
    /// </summary>
    public static IApplicationBuilder UseCallerCancellation(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            try
            {
                await next(context);
            }
            catch (Exception exception) when (IsCallerCancellation(context, exception))
            {
                if (!context.Response.HasStarted)
                    context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
            }
        });

    /// <summary>
    /// A rule for <see cref="Infrastructure.Observability.ExpectedLevelSink"/>: an Error logged with the cancellation of
    /// the current request, once its caller has gone, is Information. JwtBearer logs any exception from its
    /// token-validated event at Error before rethrowing it, and that event's service-token check waits on the database
    /// with the request's token.
    /// </summary>
    public static Func<LogEvent, LogEventLevel?> ExpectedLevel(IHttpContextAccessor accessor) => logEvent =>
        logEvent.Level >= LogEventLevel.Error
        && logEvent.Exception is { } exception
        && accessor.HttpContext is { } context
        && IsCallerCancellation(context, exception)
            ? LogEventLevel.Information
            : null;
}
