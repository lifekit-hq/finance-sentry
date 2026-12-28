namespace FinanceSentry.Infrastructure.Observability;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Serilog.Events;

/// <summary>
/// EF Core's read of a migrations history table, <c>SELECT "MigrationId", "ProductVersion" FROM &lt;history table&gt;</c>.
/// Npgsql's migrator runs it before the table exists and takes "relation does not exist" to mean no migration has
/// been applied yet, so on a fresh database the first read of every module's history table fails, and EF logs that
/// failed command at Error although nothing went wrong.
/// </summary>
public static class MigrationHistoryRead
{
    private const string ReadStart = "SELECT \"MigrationId\", \"ProductVersion\"";

    /// <summary>
    /// <see cref="LogEventLevel.Information"/> for EF's failed-command event on this read; null for any other event.
    /// EF logs a failed command without its exception, so a missing table cannot be told apart from another cause
    /// here. Any other cause reaches the read's caller, which logs it: a startup migration failure stops the API with
    /// a Critical line, and the <c>migrations</c> readiness check reports Unhealthy.
    /// </summary>
    public static LogEventLevel? ExpectedLevel(LogEvent logEvent) =>
        LogEventFields.EventId(logEvent) == RelationalEventId.CommandError.Id
        && LogEventFields.Text(logEvent, "SourceContext") == DbLoggerCategory.Database.Command.Name
        && LogEventFields.Text(logEvent, "commandText") is { } command
        && command.StartsWith(ReadStart, StringComparison.Ordinal)
            ? LogEventLevel.Information
            : null;
}
