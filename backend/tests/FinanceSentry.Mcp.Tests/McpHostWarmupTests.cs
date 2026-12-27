using System.Text.Json;
using FinanceSentry.Infrastructure.Persistence;
using FinanceSentry.Modules.Auth.Infrastructure.Persistence;
using FinanceSentry.Modules.BankSync.Infrastructure.Persistence;
using FinanceSentry.Modules.BrokerageSync.Infrastructure.Persistence;
using FinanceSentry.Modules.Companion.Infrastructure.Persistence;
using FinanceSentry.Modules.CryptoSync.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinanceSentry.Mcp.Tests;

/// <summary>
/// The MCP HTTP host's start-up warm-up (<see cref="DbContextWarmup"/>). After a restart the host's first session took
/// 3-4 s and each first read 1-5 s, against 50-400 ms for the same calls later, because each built the database
/// contexts it used. The host runs as <see cref="McpHttpHostFixture"/> boots it: the Auth store in memory and every
/// other module on an unreachable Postgres, so each relational context builds its model and then fails to connect.
/// </summary>
public sealed class McpHostWarmupTests(McpHttpHostFixture host) : IClassFixture<McpHttpHostFixture>
{
    private static readonly TimeSpan WarmupBudget = TimeSpan.FromMinutes(1);

    // initialize authenticates through the Auth store; get_pending_companion_events reads Companion, and get_sync_health
    // the three sync modules.
    private static readonly Type[] ScheduledReadContexts =
    [
        typeof(AuthDbContext),
        typeof(CompanionDbContext),
        typeof(BankSyncDbContext),
        typeof(CryptoSyncDbContext),
        typeof(BrokerageSyncDbContext),
    ];

    [Fact]
    public async Task Warmup_BuildsTheModelOfEveryDatabaseContextTheModulesRegister()
    {
        var results = await host.Services.GetRequiredService<DbContextWarmup>().Completion.WaitAsync(WarmupBudget);

        var isService = host.Services.GetRequiredService<IServiceProviderIsService>();
        var registered = McpServiceRegistration.ModuleAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.IsSubclassOf(typeof(DbContext)) && !type.IsAbstract && isService.IsService(type))
            .ToList();

        registered.Should().Contain(ScheduledReadContexts);
        results.Select(r => r.ContextType).Should().BeEquivalentTo(registered);
        results.Should().OnlyContain(r => r.ModelBuilt);
    }

    [Fact]
    public async Task Ready_ReportsTheWarmupHealthy_OnceItHasTriedEveryContext_EvenWhenTheDatabaseIsUnreachable()
    {
        await host.Services.GetRequiredService<DbContextWarmup>().Completion.WaitAsync(WarmupBudget);

        var response = await host.Client.GetAsync(McpPlatformEndpoints.ReadyPath);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var warmup = body.RootElement.GetProperty("checks").EnumerateArray()
            .Should().ContainSingle(c => c.GetProperty("name").GetString() == DbContextWarmupHealthCheck.Name).Subject;
        warmup.GetProperty("status").GetString().Should().Be("Healthy");
    }
}
