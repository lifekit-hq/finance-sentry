namespace FinanceSentry.Infrastructure.Observability;

using Serilog.Core;
using Serilog.Events;

/// <summary>
/// Writes an event that <paramref name="expectedLevel"/> names as expected at the lower level it returns, and every
/// other event as it came. A rule can only lower a level: an answer at or above the event's own level is ignored.
/// </summary>
public sealed class ExpectedLevelSink(ILogEventSink inner, Func<LogEvent, LogEventLevel?> expectedLevel) : ILogEventSink
{
    public void Emit(LogEvent logEvent)
    {
        if (expectedLevel(logEvent) is { } level && level < logEvent.Level)
        {
            // A Serilog event's level is fixed when it is created, so the lowered event is a copy.
            logEvent = new LogEvent(
                logEvent.Timestamp,
                level,
                logEvent.Exception,
                logEvent.MessageTemplate,
                logEvent.Properties.Select(property => new LogEventProperty(property.Key, property.Value)),
                logEvent.TraceId ?? default,
                logEvent.SpanId ?? default);
        }

        inner.Emit(logEvent);
    }
}
