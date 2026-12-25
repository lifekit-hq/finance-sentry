namespace FinanceSentry.Tests.Unit.Observability;

using System.Text.Json;
using FinanceSentry.Infrastructure.Observability;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;
using Serilog.Formatting;
using Serilog.Formatting.Compact;
using Xunit;

/// <summary>
/// The shared Serilog configuration escapes a line break in any logged value (the class CodeQL's
/// cs/log-forging rule names), so a ticker that reaches a log line without <c>LogValue.Escape</c> at its
/// call site, such as one a job reads back from the database or a request path, still renders as one
/// line. Logs through a Microsoft.Extensions.Logging logger, the way application code does, over the
/// pipeline <see cref="SerilogConfiguration"/> builds, and reads the line the console's formatter writes.
/// </summary>
public class LogValueEnricherTests
{
    [Fact]
    public void A_ticker_with_a_line_break_renders_as_one_line_with_the_break_escaped()
    {
        var line = LogOneLine(logger =>
            logger.LogWarning("Quote lookup failed for {Ticker}", "MSFT\nINFO forged line"));

        using var doc = JsonDocument.Parse(line);
        doc.RootElement.GetProperty("@m").GetString()
            .Should().Be(@"Quote lookup failed for ""MSFT\u000AINFO forged line""");
        doc.RootElement.GetProperty("Ticker").GetString().Should().Be(@"MSFT\u000AINFO forged line");
    }

    [Fact]
    public void A_request_path_with_a_line_break_in_the_request_scope_is_escaped()
    {
        var line = LogOneLine(logger =>
        {
            using (logger.BeginScope(new Dictionary<string, object> { ["RequestPath"] = "/api/v1/research/MSFT\r\nX" }))
                logger.LogInformation("Request finished");
        });

        using var doc = JsonDocument.Parse(line);
        doc.RootElement.GetProperty("RequestPath").GetString().Should().Be(@"/api/v1/research/MSFT\u000D\u000AX");
    }

    [Fact]
    public void A_line_break_inside_a_destructured_value_is_escaped()
    {
        var item = new
        {
            Ticker = "MSFT\nX",
            Tags = new[] { "core\nX" },
            Notes = new Dictionary<string, string> { ["MSFT\nX"] = "hold\nX" },
        };

        var line = LogOneLine(logger => logger.LogInformation("Saved {@Item}", item));

        using var doc = JsonDocument.Parse(line);
        var logged = doc.RootElement.GetProperty("Item");
        logged.GetProperty("Ticker").GetString().Should().Be(@"MSFT\u000AX");
        logged.GetProperty("Tags")[0].GetString().Should().Be(@"core\u000AX");
        logged.GetProperty("Notes").GetProperty(@"MSFT\u000AX").GetString().Should().Be(@"hold\u000AX");
    }

    [Fact]
    public void A_value_without_control_characters_logs_as_it_was()
    {
        var line = LogOneLine(logger =>
            logger.LogInformation("Quote for {Ticker} at {Price}", "BRK.B", 412.5m));

        using var doc = JsonDocument.Parse(line);
        doc.RootElement.GetProperty("@m").GetString().Should().Be(@"Quote for ""BRK.B"" at 412.5");
        doc.RootElement.GetProperty("Ticker").GetString().Should().Be("BRK.B");
    }

    private static string LogOneLine(Action<Microsoft.Extensions.Logging.ILogger> write)
    {
        var output = new StringWriter();
        var configuration = new LoggerConfiguration();
        SerilogConfiguration.Configure(
            new HostBuilderContext(new Dictionary<object, object>()) { Configuration = new ConfigurationBuilder().Build() },
            configuration);

        using (var serilog = configuration
                   .WriteTo.Sink(new FormattingSink(new RenderedCompactJsonFormatter(), output))
                   .CreateLogger())
        using (var factory = new SerilogLoggerFactory(serilog))
        {
            write(factory.CreateLogger("FinanceSentry.Modules.Research.Application.Services.ThesisEventRecorder"));
        }

        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        lines.Should().ContainSingle();
        return lines[0];
    }

    /// <summary>Captures what the console formatter writes, beside the console sink the configuration adds.</summary>
    private sealed class FormattingSink(ITextFormatter formatter, TextWriter output) : ILogEventSink
    {
        public void Emit(LogEvent logEvent) => formatter.Format(logEvent, output);
    }
}
