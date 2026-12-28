namespace FinanceSentry.Infrastructure.Observability;

using Serilog.Events;

/// <summary>
/// Reads the properties a Microsoft.Extensions.Logging event carries into Serilog: its <c>EventId</c> as a
/// structure of <c>Id</c> and <c>Name</c>, and its message arguments and <c>SourceContext</c> as scalars.
/// </summary>
public static class LogEventFields
{
    public static int? EventId(LogEvent logEvent) =>
        logEvent.Properties.TryGetValue("EventId", out var value)
        && value is StructureValue structure
        && structure.Properties.FirstOrDefault(p => p.Name == "Id")?.Value is ScalarValue { Value: int id }
            ? id
            : null;

    /// <summary>A scalar property as text (an enum as its name); null when the event has no such scalar.</summary>
    public static string? Text(LogEvent logEvent, string property) =>
        logEvent.Properties.TryGetValue(property, out var value) && value is ScalarValue scalar
            ? scalar.Value?.ToString()
            : null;
}
