namespace FinanceSentry.Infrastructure.Observability;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using FinanceSentry.Infrastructure.ErrorReporting;
using Serilog;
using Serilog.Configuration;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Compact;

/// <summary>
/// Central Serilog setup (FR-003/011). Console output is one compact JSON object per line — the
/// platform contract's "JSON logs with a trace id on stdout" (guardrail 1, spec 048): the box log
/// agent reads stdout and ships it to Loki, so the rendered message (<c>@m</c>) plus the W3C trace and
/// span ids Serilog 4 captures from <see cref="System.Diagnostics.Activity.Current"/> (<c>@tr</c>/<c>@sp</c>)
/// is what every downstream reader sees. The api writes no Loki or file sink; its only other sink is the error tracker's, which sees an event after the expected-level lowering (<see cref="ErrorTracker"/>).
/// Suppresses the EF Core <c>Database.Command</c> SQL flood that made grep-based triage slow (FR-011,
/// override-able via config), enriches every event with a bounded <c>module</c> + <c>app</c>, and escapes
/// line breaks and other control characters in every property value (<see cref="LogValueEnricher"/>).
/// An event that is expected although its source logs it at Error is written at a lower level
/// (<see cref="ExpectedLevelSink"/>): EF's failed read of a migrations history table that does not exist yet
/// (<see cref="MigrationHistoryRead"/>), and whichever events the host names.
/// </summary>
public static class SerilogConfiguration
{
    private const string AppName = "finance-sentry";

    /// <summary>
    /// The api's setup, tagged <c>app=finance-sentry</c>, for the <c>UseSerilog</c> callback that receives the
    /// host's services. <paramref name="expectedLevel"/> names the api's own expected events, and every sink in
    /// <paramref name="hostSinks"/> (a test host's capture) receives what the console does.
    /// </summary>
    public static void Configure(
        HostBuilderContext context,
        LoggerConfiguration loggerConfiguration,
        IEnumerable<ILogEventSink> hostSinks,
        Func<LogEvent, LogEventLevel?> expectedLevel)
        => Configure(context, loggerConfiguration, AppName, hostSinks, expectedLevel);

    /// <summary>
    /// The same setup for another host of this product (the MCP server), tagged with its own
    /// <c>app</c> so the shared log stream tells the processes apart, for the <c>UseSerilog</c> callback that
    /// receives the host's services: <paramref name="expectedLevel"/> names the host's own expected events from its
    /// services, and every <see cref="ILogEventSink"/> they hold (a test host's capture) receives what the console does.
    /// </summary>
    public static Action<HostBuilderContext, IServiceProvider, LoggerConfiguration> For(
        string appName, Func<IServiceProvider, Func<LogEvent, LogEventLevel?>> expectedLevel)
        => (context, services, loggerConfiguration) => Configure(
            context, loggerConfiguration, appName, services.GetServices<ILogEventSink>(), expectedLevel(services));

    private static void Configure(
        HostBuilderContext context,
        LoggerConfiguration loggerConfiguration,
        string appName,
        IEnumerable<ILogEventSink> hostSinks,
        Func<LogEvent, LogEventLevel?> hostExpectedLevel)
    {
        var configuration = context.Configuration;

        loggerConfiguration
            .ReadFrom.Configuration(configuration)
            // EF SQL is the noise that slowed incident triage — keep it at Warning by default; a
            // Serilog:MinimumLevel:Override in config can raise it back to Debug without a code change.
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .Enrich.With<ModuleEnricher>()
            .Enrich.WithProperty("app", appName)
            // Last: root enrichers run after the request scope's and a contextual logger's properties
            // are attached, so this one sees every property the line will render.
            .Enrich.With<LogValueEnricher>()
            .WriteTo.Sink(LoggerSinkConfiguration.Wrap(
                sink => new ExpectedLevelSink(
                    sink, logEvent => MigrationHistoryRead.ExpectedLevel(logEvent) ?? hostExpectedLevel(logEvent)),
                writeTo =>
                {
                    writeTo.Console(new RenderedCompactJsonFormatter());
                    // Inside the wrap, so an event written below Error here is not reported either.
                    writeTo.Sentry(ErrorTracker.ApplySink);
                    foreach (var sink in hostSinks)
                        writeTo.Sink(sink);
                }));
    }
}
