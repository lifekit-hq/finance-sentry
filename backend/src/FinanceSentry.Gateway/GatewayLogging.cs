namespace FinanceSentry.Gateway;

using System.Diagnostics;
using Serilog.Events;

/// <summary>
/// What the gateway writes to stdout (platform contract, spec 048: JSON logs carrying a trace id). The
/// contract reads only the last lines of the log, so lines without a trace id must not crowd out the
/// ones that have one.
/// </summary>
public static class GatewayLogging
{
    private const string ProbeCompletedEvent = "DestinationActiveProbingCompleted";

    /// <summary>
    /// A request is logged only when its caller sent a W3C <c>traceparent</c>; <see cref="LogEventLevel.Verbose"/>
    /// is below the configured minimum, so every other request stays unlogged.
    /// </summary>
    public static LogEventLevel RequestLevel(HttpContext context, double elapsedMs, Exception? exception) =>
        ActivityContext.TryParse(context.Request.Headers.TraceParent, context.Request.Headers.TraceState, out _)
            ? LogEventLevel.Information
            : LogEventLevel.Verbose;

    /// <summary>
    /// YARP reports every completed active health probe at Information, whatever it answered. A 2xx one
    /// repeats every few seconds and says nothing; any other answer is kept.
    /// </summary>
    public static bool IsSuccessfulHealthProbe(LogEvent logEvent) =>
        logEvent.Properties.TryGetValue("EventId", out var eventId)
        && eventId is StructureValue structure
        && structure.Properties.Any(p => p.Name == "Name" && p.Value is ScalarValue { Value: ProbeCompletedEvent })
        && logEvent.Properties.TryGetValue("responseCode", out var code)
        && code is ScalarValue { Value: int and >= 200 and < 300 };
}
