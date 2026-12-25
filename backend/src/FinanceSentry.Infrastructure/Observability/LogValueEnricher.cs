namespace FinanceSentry.Infrastructure.Observability;

using FinanceSentry.Core.Utils;
using Serilog.Core;
using Serilog.Events;

/// <summary>
/// Applies <see cref="LogValue"/> to every string in every event's properties, nested values included,
/// so a value that reaches a log line without passing through <see cref="LogValue.Escape(string?)"/> at
/// its call site, such as a ticker a job reads back from the database or a request path, still cannot
/// put a line break into the rendered message. The message template and the exception are left as they
/// are: the template is code, and a stack trace's line breaks are its own.
/// </summary>
public sealed class LogValueEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        List<LogEventProperty>? escaped = null;
        foreach (var (name, value) in logEvent.Properties)
        {
            var safe = Escape(value);
            if (!ReferenceEquals(safe, value))
                (escaped ??= []).Add(new LogEventProperty(name, safe));
        }

        // Collected first: the property dictionary cannot change while it is enumerated.
        if (escaped is null)
            return;
        foreach (var property in escaped)
            logEvent.AddOrUpdateProperty(property);
    }

    // Each case returns the instance it was given when nothing inside it changed, which is how Enrich
    // tells that a property needs no update.
    private static LogEventPropertyValue Escape(LogEventPropertyValue value) => value switch
    {
        ScalarValue { Value: string text } => EscapeText(value, text),
        SequenceValue sequence => EscapeSequence(sequence),
        StructureValue structure => EscapeStructure(structure),
        DictionaryValue dictionary => EscapeDictionary(dictionary),
        _ => value,
    };

    private static LogEventPropertyValue EscapeText(LogEventPropertyValue value, string text)
    {
        var safe = LogValue.Escape(text);
        return string.Equals(safe, text, StringComparison.Ordinal) ? value : new ScalarValue(safe);
    }

    private static LogEventPropertyValue EscapeSequence(SequenceValue sequence)
    {
        LogEventPropertyValue[]? elements = null;
        for (var i = 0; i < sequence.Elements.Count; i++)
        {
            var safe = Escape(sequence.Elements[i]);
            if (ReferenceEquals(safe, sequence.Elements[i]))
                continue;
            elements ??= [.. sequence.Elements];
            elements[i] = safe;
        }

        return elements is null ? sequence : new SequenceValue(elements);
    }

    private static LogEventPropertyValue EscapeStructure(StructureValue structure)
    {
        LogEventProperty[]? properties = null;
        for (var i = 0; i < structure.Properties.Count; i++)
        {
            var property = structure.Properties[i];
            var safe = Escape(property.Value);
            if (ReferenceEquals(safe, property.Value))
                continue;
            properties ??= [.. structure.Properties];
            properties[i] = new LogEventProperty(property.Name, safe);
        }

        return properties is null ? structure : new StructureValue(properties, structure.TypeTag);
    }

    private static LogEventPropertyValue EscapeDictionary(DictionaryValue dictionary)
    {
        var changed = false;
        // DictionaryValue's constructor throws on a repeated key, and two keys can escape to the same
        // text ("A\n" and a literal "A\u000A"); the indexer keeps the last one instead.
        var elements = new Dictionary<ScalarValue, LogEventPropertyValue>(dictionary.Elements.Count);
        foreach (var (key, element) in dictionary.Elements)
        {
            var safeKey = (ScalarValue)Escape(key);
            var safeElement = Escape(element);
            changed |= !ReferenceEquals(safeKey, key) || !ReferenceEquals(safeElement, element);
            elements[safeKey] = safeElement;
        }

        return changed ? new DictionaryValue(elements) : dictionary;
    }
}
