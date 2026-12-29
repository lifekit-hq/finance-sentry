using FinanceSentry.Infrastructure.ErrorReporting;
using Serilog;
using Serilog.Core;
using FinanceSentry.API.Adapters;
using FinanceSentry.API.Authentication;
using FinanceSentry.API.Commands;
using FinanceSentry.API.Conventions;
using FinanceSentry.API.Errors;
using FinanceSentry.Integration;
using FinanceSentry.API.Hangfire;
using FinanceSentry.API.Logging;
using FinanceSentry.API.Migrations;
using FinanceSentry.API.Modules;
using FinanceSentry.Infrastructure.Auth;
using FinanceSentry.Infrastructure.Fx;
using FinanceSentry.Infrastructure.Observability;
using FinanceSentry.Infrastructure.Observability.HealthChecks;
using FinanceSentry.Core.Auth;
using FinanceSentry.Modules.BankSync.Infrastructure.Jobs;
using FinanceSentry.Modules.Research.Domain.Ports;
using Hangfire;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using FinanceSentry.Core.Api;
using Microsoft.OpenApi;
using DashboardObservability = FinanceSentry.Infrastructure.Observability.Hangfire;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<StartupReadiness>();
builder.Host.UseSerilog((context, services, configuration) => SerilogConfiguration.Configure(
    context,
    configuration,
    services.GetServices<ILogEventSink>(),
    StartupLogLevels.ExpectedLevel(services.GetRequiredService<StartupReadiness>())));
builder.WebHost.AddErrorReporting("finance-sentry-api");

// Edge gateway (025, FR-006): honor X-Forwarded-* set by the reverse proxy so the real client IP
// and scheme reach Serilog request logs — instead of the gateway's bridge address. Only the hops named
// in ForwardedHeaders:KnownProxies / ForwardedHeaders:KnownNetworks are trusted (prod: the gateway's
// fixed address on the edge network); unset trusts loopback only, even where
// ASPNETCORE_FORWARDEDHEADERS_ENABLED=true (the Docker image) would otherwise trust every sender.
builder.Services.AddOptions<ForwardedHeadersOptions>().Configure<IConfiguration>((options, config) =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
        | ForwardedHeaders.XForwardedProto
        | ForwardedHeaders.XForwardedHost;
    TrustedForwarders.Apply(options, config);
});

builder.Services.AddCors(options =>
    options.AddPolicy("Frontend", policy => policy
        .WithOrigins("http://localhost:4200")
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials()));

builder.Services.AddControllers(options =>
    options.Conventions.Add(new ApiVersionPrefixConvention("api/v1")));
builder.Services.AddApiErrorHandling();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() { Title = "Finance Sentry API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Enter JWT Bearer token"
    });
});

builder.Services.AddAllModules(builder.Configuration);

// After AddAllModules: Identity (Auth module) registers its cookie scheme as the default; the API authenticates
// with JwtBearer and requires an authenticated user on every endpoint not marked [AllowAnonymous].
builder.Services.AddApiAuthentication();

// Owner query filter: per-user DbContexts scope their rows to the authenticated request principal; outside a
// request (Hangfire jobs) there is no user and cross-user jobs opt out of the filter explicitly.
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpContextCurrentUser>();

// 039: cross-module read ports (adapters live in the host — neither module references the other).
builder.Services.AddCrossModulePorts();

// 421/US3: Research → Agent narration port. Registered here rather than in AddCrossModulePorts
// because Mcp→Integration and Agent→Mcp make an Integration→Agent reference circular.
builder.Services.AddScoped<ILedgerNarrator, LedgerNarratorAdapter>();

builder.Services.AddExchangeRates(builder.Configuration);

builder.Services.AddHangfireServices(builder.Configuration, builder.Environment);

// Job registration runs after the host is listening (see RecurringJobRegistrationService).
builder.Services.AddRecurringJobRegistration(builder.Environment);

// OpenTelemetry metrics (FR-001/002) — ASP.NET Core + runtime + custom job meter, exposed at /metrics —
// plus the HTTP trace spine (spec 023 amendment, 2026-09-13): ASP.NET Core + HttpClient + Npgsql spans via OTLP/HTTP.
builder.Services.AddObservabilityMetrics(builder.Configuration);

// Records whether MigrateAllModules skipped migrations (database unreachable at startup) so the
// "migrations" readiness check below can name that as the cause once the database is back.
builder.Services.AddSingleton<StartupMigrationStatus>();

builder.Services.AddHealthChecks()
    .AddNpgSql(
        builder.Configuration.GetConnectionString("Default")!,
        name: "database",
        tags: ["ready"])
    .AddHangfire(
        options => options.MinimumAvailableServers = 1,
        name: StartupReadiness.HangfireCheck,
        tags: ["ready"])
    .AddCheck<StartupMigrationsHealthCheck>(
        StartupMigrationsHealthCheck.Name,
        tags: ["ready"])
    .AddCheck<RecurringJobRegistrationHealthCheck>(
        RecurringJobRegistrationHealthCheck.Name,
        tags: ["ready"]);

// Policies attach to endpoints below (a default on every controller action, overrides via
// [EnableRateLimiting] on the anonymous auth endpoints and the health probe).
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy(RateLimitingPolicies.Authenticated, RateLimitPartitions.Authenticated);
    options.AddPolicy(RateLimitingPolicies.Anonymous, RateLimitPartitions.Anonymous);
    options.AddPolicy(RateLimitingPolicies.AuthSession, RateLimitPartitions.AuthSession);
    options.AddPolicy(RateLimitingPolicies.Exempt, RateLimitPartitions.Exempt);
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
});

var app = builder.Build();
ErrorTracker.Start(app.Services);
if (await ErrorTracker.TryReportTestAsync(args, app.Services, "finance-sentry-api"))
    return;

var startup = app.Services.GetRequiredService<StartupReadiness>();
app.Lifetime.ApplicationStarted.Register(startup.HostStarted);

// The static Serilog logger exists from here; last-chance hook so a crash is flushed to the log file.
FatalErrorHook.Register();

app.MigrateAllModules();

// One-shot maintenance verb (e.g. `dotnet FinanceSentry.API.dll recategorize [userId]`).
// Runs the task and exits without ever starting the web server.
if (args.Length > 0 && args[0] == RecategorizationCommand.Verb)
{
    await RecategorizationCommand.RunAsync(app.Services, args);
    return;
}

if (args.Length > 0 && args[0] == RepairRetiredPendingCommand.Verb)
{
    await RepairRetiredPendingCommand.RunAsync(app.Services, args);
    return;
}

if (args.Length > 0 && args[0] == RepairNetWorthHistoryCommand.Verb)
{
    await RepairNetWorthHistoryCommand.RunAsync(app.Services, args);
    return;
}

if (args.Length > 0 && args[0] == RepairCoverageHoleStartCommand.Verb)
{
    await RepairCoverageHoleStartCommand.RunAsync(app.Services, args);
    return;
}

if (args.Length > 0 && args[0] == RepriceCoinEventsCommand.Verb)
{
    await RepriceCoinEventsCommand.RunAsync(app.Services, args);
    return;
}

if (args.Length > 0 && args[0] == RecordDataFixCommand.Verb)
{
    await RecordDataFixCommand.RunAsync(app.Services, args);
    return;
}

if (args.Length > 0 && args[0] == SubscriptionDetectionCommand.Verb)
{
    await SubscriptionDetectionCommand.RunAsync(app.Services, args);
    return;
}

// Feature 024 retention/backup verbs (retention-purge [--dry-run] · db-backup · db-restore-verify).
if (args.Length > 0 && RetentionCommand.Handles(args[0]))
{
    await RetentionCommand.RunAsync(app.Services, args);
    return;
}

// Must run before request logging so logs capture the real client IP (025, FR-006).
app.UseForwardedHeaders();
app.UseSerilogRequestLogging(options =>
{
    options.GetLevel = StartupLogLevels.RequestLevel(startup, options.GetLevel);
    // The static logger belongs to the last host built in this process; this host's own logger
    // sends request lines to its own sinks.
    options.Logger = app.Services.GetRequiredService<Serilog.ILogger>();
});
app.UseCors("Frontend");
app.UseExceptionHandler();
app.UseAuthentication();
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseAuthorization();

// Every controller action without its own rate-limit attribute gets the authenticated policy.
app.MapControllers().Finally(endpoint =>
{
    if (!endpoint.Metadata.Any(m => m is EnableRateLimitingAttribute or DisableRateLimitingAttribute))
    {
        endpoint.Metadata.Add(new EnableRateLimitingAttribute(RateLimitingPolicies.Authenticated));
    }
});

// Hangfire dashboard (FR-004): ops.admin only (AuthPolicies.RequireOwner) in every environment, backed by
// durable Postgres storage so history/schedule survive restarts.
app.MapHangfireDashboardWithAuthorizationPolicy(AuthPolicies.RequireOwner, "/hangfire", new DashboardOptions
{
    DisplayStorageConnectionString = false,
    DashboardTitle = "Finance Sentry · Hangfire",
});

// Prometheus exposition (FR-001) — scrape-only / not on the public funnel (FR-006).
app.MapObservabilityMetricsEndpoint().AllowAnonymous();

// Readiness (SC-003): overall + per-dependency status.
app.MapHealthChecks(StartupReadiness.Path, new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = (context, report) =>
    {
        startup.Answered(report.Status);
        return ReadinessResponseWriter.WriteAsync(context, report);
    },
}).AllowAnonymous();

// Record per-job outcome + duration metrics as jobs reach terminal states (FR-002).
GlobalJobFilters.Filters.Add(
    new DashboardObservability.JobMetricsFilter(
        app.Services.GetRequiredService<JobMetrics>(),
        app.Services.GetRequiredService<ILogger<DashboardObservability.JobMetricsFilter>>()));

// Feed finance_job_consecutive_failures{job}; the Grafana rule finance-job-consecutive-failures alerts on it (#935).
GlobalJobFilters.Filters.Add(new DashboardObservability.ConsecutiveFailureGaugeFilter(
    new DashboardObservability.HangfireJobFailureStreakStore(),
    app.Services.GetRequiredService<JobMetrics>()));

// Publish each registered recurring job's persisted streak so finance_job_consecutive_failures exists from
// startup (the streak is durable; the gauge is in-memory). Best-effort: storage may be unreachable.
if (!app.Services.GetRequiredService<StartupMigrationStatus>().MigrationsSkipped)
{
    try
    {
        DashboardObservability.JobFailureGaugePrimer.Seed(
            app.Services.GetRequiredService<JobStorage>(),
            new DashboardObservability.HangfireJobFailureStreakStore(),
            app.Services.GetRequiredService<JobMetrics>());
    }
    catch (Exception ex)
    {
        Log.Warning(ex, "Could not seed finance_job_consecutive_failures; it will populate on each job's next outcome.");
    }
}

// Propagate trace context into job execution spans (spec 023 amendment, #616).
GlobalJobFilters.Filters.Add(new DashboardObservability.HangfireTracingFilter());

// Mark a manual dashboard Requeue so HangfireTracingFilter links it like an automatic retry
// instead of re-parenting it onto a possibly day-old request trace (#616 follow-up).
GlobalJobFilters.Filters.Add(new DashboardObservability.HangfireManualRequeueDetectionFilter());

// Invariant: the startup sweeps (a reap-all of sync state) run once, here, before the host serves and
// before the Hangfire server starts. They must never run after the API is serving — a reap-all then
// would fail live syncs.
StartupSweeps.Enqueue(app.Services);

app.Run();

public partial class Program { }
