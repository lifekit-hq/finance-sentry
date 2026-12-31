namespace FinanceSentry.Tests.Unit.Http;

using Microsoft.Extensions.Logging;

/// <summary>
/// Keeps every line the host's loggers write, with its level, event name and structured properties, so a test reads
/// what a pipeline's own telemetry logged (Polly's lines included) rather than what a stand-in was told to return.
/// </summary>
internal sealed class RecordingLoggerProvider : ILoggerProvider
{
    private readonly List<LogEntry> _entries = [];

    public IReadOnlyList<LogEntry> Entries
    {
        get
        {
            lock (_entries)
                return [.. _entries];
        }
    }

    public ILogger CreateLogger(string categoryName) => new Recorder(this, categoryName);

    public void Dispose()
    {
    }

    private sealed class Recorder(RecordingLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var properties = state is IEnumerable<KeyValuePair<string, object?>> pairs
                ? pairs.ToDictionary(pair => pair.Key, pair => pair.Value)
                : [];
            lock (owner._entries)
                owner._entries.Add(new LogEntry(category, logLevel, eventId.Name, properties));
        }
    }
}

internal sealed record LogEntry(
    string Category, LogLevel Level, string? Event, IReadOnlyDictionary<string, object?> Properties);
