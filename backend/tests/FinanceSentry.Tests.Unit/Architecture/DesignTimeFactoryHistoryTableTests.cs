namespace FinanceSentry.Tests.Unit.Architecture;

using FinanceSentry.API.Modules;
using FinanceSentry.Core.Auth;
using FinanceSentry.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

/// <summary>
/// <c>dotnet ef</c> builds a module's context through its design-time factory; the app builds it from the module's
/// registration. Each names the migrations history table. When they differ, <c>dotnet ef</c> reads a table the app
/// never wrote: it lists every applied migration as pending, and the runbook's rollback
/// (<c>database update &lt;earlier migration&gt;</c>) applies migrations again instead of running <c>Down</c>.
/// The Alerts, BankSync, CryptoSync, BrokerageSync and Subscriptions factories had that bug. One case per context
/// the app registers compares the two.
/// </summary>
public class DesignTimeFactoryHistoryTableTests
{
    private static readonly IConfiguration Configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = "Host=postgres;Port=5432;Database=finance_sentry;Username=finance_user",
        })
        .Build();

    private static readonly Lazy<IServiceCollection> AppRegistrations = new(() =>
    {
        var services = new ServiceCollection();
        services.AddAllModules(Configuration);
        // Program.cs registers the request's person; Wealth's audited-write interceptor needs one to build its options.
        services.AddScoped<ICurrentUser>(_ => NoCurrentUser.Instance);
        return services;
    });

    private static readonly Lazy<ServiceProvider> AppServices = new(() => AppRegistrations.Value.BuildServiceProvider());

    public static TheoryData<string> ContextsWithDesignTimeFactory()
    {
        var data = new TheoryData<string>();
        foreach (var context in RegisteredContexts().Where(c => DesignTimeFactoryOf(c) is not null))
        {
            data.Add(context.Name);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(ContextsWithDesignTimeFactory))]
    public void Design_time_factory_reads_the_history_table_the_app_writes(string contextName)
    {
        var contextType = RegisteredContexts().Single(c => c.Name == contextName);
        var factoryType = DesignTimeFactoryOf(contextType)!;

        using var scope = AppServices.Value.CreateScope();
        var appOptions = (IDbContextOptions)scope.ServiceProvider.GetRequiredService(
            typeof(DbContextOptions<>).MakeGenericType(contextType));

        var factoryBase = typeof(DesignTimeDbContextFactoryBase<>).MakeGenericType(contextType);
        factoryBase.IsAssignableFrom(factoryType).Should().BeTrue(
            "{0} should derive from {1}, which every module's factory uses", factoryType.Name, factoryBase.Name);
        var create = factoryBase.GetMethod(
            nameof(DesignTimeDbContextFactoryBase<DbContext>.CreateDbContext), [typeof(IConfiguration)])!;
        using var designTimeContext = (DbContext)create.Invoke(Activator.CreateInstance(factoryType), [Configuration])!;

        HistoryTable(designTimeContext.GetService<IDbContextOptions>()).Should().Be(
            HistoryTable(appOptions),
            "dotnet ef through {0} must read the history table the app records {1}'s migrations in",
            factoryType.Name, contextType.Name);
    }

    private static IEnumerable<Type> RegisteredContexts() => AppRegistrations.Value
        .Select(d => d.ServiceType)
        .Where(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(DbContextOptions<>))
        .Select(t => t.GetGenericArguments()[0])
        .Distinct();

    private static Type? DesignTimeFactoryOf(Type contextType)
    {
        var factoryInterface = typeof(IDesignTimeDbContextFactory<>).MakeGenericType(contextType);
        return contextType.Assembly.GetTypes()
            .SingleOrDefault(t => t is { IsClass: true, IsAbstract: false } && factoryInterface.IsAssignableFrom(t));
    }

    private static string HistoryTable(IDbContextOptions options)
    {
        var relational = RelationalOptionsExtension.Extract(options);
        return $"{relational.MigrationsHistoryTableSchema}.{relational.MigrationsHistoryTableName}";
    }
}
