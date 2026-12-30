namespace FinanceSentry.Tests.Unit.Logging;

using Microsoft.Extensions.Logging;

/// <summary>An <see cref="ILogger{T}"/> that keeps the level and exception of every line written to it.</summary>
public sealed class RecordingLogger<T> : ILogger<T>
{
    private readonly List<(LogLevel Level, Exception? Exception)> _entries = [];

    public IReadOnlyList<(LogLevel Level, Exception? Exception)> Entries
    {
        get
        {
            lock (_entries)
                return [.. _entries];
        }
    }

    /// <summary>The levels of the lines that carry <paramref name="exception"/>.</summary>
    public IEnumerable<LogLevel> LevelsOf(Exception exception) =>
        Entries.Where(entry => ReferenceEquals(entry.Exception, exception)).Select(entry => entry.Level);

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        lock (_entries)
            _entries.Add((logLevel, exception));
    }
}
