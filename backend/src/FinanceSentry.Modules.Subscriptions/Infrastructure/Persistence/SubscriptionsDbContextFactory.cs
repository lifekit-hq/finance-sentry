namespace FinanceSentry.Modules.Subscriptions.Infrastructure.Persistence;

using FinanceSentry.Core.Auth;
using FinanceSentry.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

public class SubscriptionsDbContextFactory() : DesignTimeDbContextFactoryBase<SubscriptionsDbContext>(SubscriptionsModule.MigrationsHistoryTable)
{
    protected override SubscriptionsDbContext Create(DbContextOptions<SubscriptionsDbContext> options, ICurrentUser currentUser)
        => new(options, currentUser);
}
