namespace FinanceSentry.Tests.Unit.Observability;

using System.Diagnostics;
using System.Globalization;
using FinanceSentry.Infrastructure.Observability;
using FluentAssertions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;
using Xunit;

/// <summary>
/// The ask to quiet expected startup Errors lowers their level and nothing else: the written event keeps its
/// message, properties, exception and trace, and a rule can never raise a level. The event is the hangfire readiness
/// check's result as a fresh boot logged it.
/// </summary>
public class ExpectedLevelSinkTests
{
    [Fact]
    public void A_lowered_event_keeps_everything_but_its_level()
    {
        var logged = HangfireCheckEnd(LogEventLevel.Error, new TimeoutException("The operation has timed out."));

        var written = Written(logged, _ => LogEventLevel.Information);

        written.Level.Should().Be(LogEventLevel.Information);
        written.Timestamp.Should().Be(logged.Timestamp);
        written.Exception.Should().BeSameAs(logged.Exception);
        written.MessageTemplate.Should().BeSameAs(logged.MessageTemplate);
        written.Properties.Should().BeEquivalentTo(logged.Properties);
        written.TraceId.Should().Be(logged.TraceId);
        written.SpanId.Should().Be(logged.SpanId);
    }

    [Fact]
    public void A_rule_cannot_raise_a_level()
    {
        var written = Written(HangfireCheckEnd(LogEventLevel.Information, null), _ => LogEventLevel.Error);

        written.Level.Should().Be(LogEventLevel.Information);
    }

    private static LogEvent Written(LogEvent logEvent, Func<LogEvent, LogEventLevel?> expectedLevel)
    {
        var inner = new CapturingSink();
        new ExpectedLevelSink(inner, expectedLevel).Emit(logEvent);
        return inner.Events.Should().ContainSingle().Subject;
    }

    private static LogEvent HangfireCheckEnd(LogEventLevel level, Exception? exception) => new(
        DateTimeOffset.Parse("2026-12-28T21:30:49.4760603Z", CultureInfo.InvariantCulture),
        level,
        exception,
        new MessageTemplateParser().Parse(
            "Health check {HealthCheckName} with status {HealthStatus} completed after {ElapsedMilliseconds}ms " +
            "with message '{HealthCheckDescription}'"),
        [
            new LogEventProperty("HealthCheckName", new ScalarValue("hangfire")),
            new LogEventProperty("HealthStatus", new ScalarValue(HealthStatus.Unhealthy)),
            new LogEventProperty("ElapsedMilliseconds", new ScalarValue(641.4157)),
            new LogEventProperty("HealthCheckDescription", new ScalarValue("0 server registered. Expected minimum 1.")),
            new LogEventProperty("RequestPath", new ScalarValue("/api/v1/health/ready")),
        ],
        ActivityTraceId.CreateFromString("927c9fcab32a73b9033192d9c70928a7"),
        ActivitySpanId.CreateFromString("b088532333684c7d"));

    private sealed class CapturingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }
}
