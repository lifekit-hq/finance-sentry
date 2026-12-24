namespace FinanceSentry.Modules.Alerts.Infrastructure.Persistence;

using FinanceSentry.Core.Auth;
using FinanceSentry.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

public class AlertsDbContextFactory() : DesignTimeDbContextFactoryBase<AlertsDbContext>(AlertsModule.MigrationsHistoryTable)
{
    protected override AlertsDbContext Create(DbContextOptions<AlertsDbContext> options, ICurrentUser currentUser)
        => new(options, currentUser);
}
