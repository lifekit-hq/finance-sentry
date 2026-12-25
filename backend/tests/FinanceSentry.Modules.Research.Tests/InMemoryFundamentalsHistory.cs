namespace FinanceSentry.Modules.Research.Tests;

using FinanceSentry.Core.Auth;
using FinanceSentry.Modules.Research.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>The real <see cref="FundamentalsHistoryStore"/> over an in-memory database of its own.</summary>
public static class InMemoryFundamentalsHistory
{
    public static FundamentalsHistoryStore Create(TimeProvider clock)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICurrentUser>(new FixedCurrentUser(null));
        var database = $"fundamentals-history-{Guid.NewGuid():N}";
        services.AddDbContext<ResearchDbContext>(o => o.UseInMemoryDatabase(database));
        return new FundamentalsHistoryStore(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), clock);
    }
}
