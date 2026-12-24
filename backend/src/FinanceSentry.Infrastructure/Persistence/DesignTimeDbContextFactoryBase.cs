namespace FinanceSentry.Infrastructure.Persistence;

using FinanceSentry.Core.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

/// <summary>
/// The <c>dotnet ef</c> factory every module repeated: connection string from configuration, the migrations history
/// table in <c>public</c> that the module's registration names, no person in scope.
/// </summary>
/// <remarks>
/// <c>migrationsHistoryTable</c> must be the table the module's <c>AddDbContext</c> names, which several modules share.
/// Given another one, <c>dotnet ef</c> reads a table the app never wrote: it lists every applied migration as pending,
/// and <c>database update &lt;earlier migration&gt;</c> applies them again instead of running <c>Down</c>.
/// </remarks>
public abstract class DesignTimeDbContextFactoryBase<TContext>(string migrationsHistoryTable) : IDesignTimeDbContextFactory<TContext>
    where TContext : DbContext
{
    public TContext CreateDbContext(string[] args)
        => CreateDbContext(new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddEnvironmentVariables()
            .Build());

    public TContext CreateDbContext(IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' not found in configuration");

        var optionsBuilder = new DbContextOptionsBuilder<TContext>();
        optionsBuilder.UseNpgsql(connectionString, b => b.MigrationsHistoryTable(migrationsHistoryTable, "public"));

        return Create(optionsBuilder.Options, NoCurrentUser.Instance);
    }

    protected abstract TContext Create(DbContextOptions<TContext> options, ICurrentUser currentUser);
}
