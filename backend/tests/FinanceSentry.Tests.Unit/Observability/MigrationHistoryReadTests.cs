namespace FinanceSentry.Tests.Unit.Observability;

using FinanceSentry.Infrastructure.Observability;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;
using Xunit;

/// <summary>
/// The ask to quiet the startup Errors a fresh boot logs: before a module's first migration, EF reads the module's
/// migrations history table, which does not exist yet, and logs the failed command at Error although Npgsql reads
/// the missing table as "no migrations applied". The shared Serilog setup writes that read at Information and every
/// other failed command at Error. Commands are logged the way EF logs a failed one (its CommandError event and
/// message), with the values a fresh boot logged.
/// </summary>
public class MigrationHistoryReadTests
{
    private const string FailedCommand =
        "Failed executing DbCommand ({elapsed}ms) [Parameters=[{parameters}], CommandType='{commandType}', " +
        "CommandTimeout='{commandTimeout}']{newLine}{commandText}";

    private static readonly EventId CommandError = new(20102, "Microsoft.EntityFrameworkCore.Database.Command.CommandError");

    [Fact]
    public void The_failed_read_of_a_migrations_history_table_is_information()
    {
        var level = LoggedLevel("""
            SELECT "MigrationId", "ProductVersion"
            FROM public.__ef_migrations_history_wealth
            ORDER BY "MigrationId";
            """);

        level.Should().Be(LogEventLevel.Information);
    }

    [Fact]
    public void Another_failed_command_stays_error()
    {
        var level = LoggedLevel("""
            SELECT a."Id", a."Name"
            FROM wealth.accounts AS a
            WHERE a."UserId" = @userId
            """);

        level.Should().Be(LogEventLevel.Error);
    }

    private static LogEventLevel LoggedLevel(string commandText)
    {
        var sink = new CapturingSink();
        var configuration = new LoggerConfiguration();
        SerilogConfiguration.Configure(
            new HostBuilderContext(new Dictionary<object, object>()) { Configuration = new ConfigurationBuilder().Build() },
            configuration,
            [sink],
            _ => null);

        using (var serilog = configuration.CreateLogger())
        using (var factory = new SerilogLoggerFactory(serilog))
        {
            factory.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command").LogError(
                CommandError, FailedCommand, "6", "", "Text", 30, Environment.NewLine, commandText);
        }

        return sink.Events.Should().ContainSingle().Subject.Level;
    }

    private sealed class CapturingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }
}
