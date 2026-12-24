namespace FinanceSentry.Modules.Budgets;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Budgets.Application.Estimates;
using FinanceSentry.Modules.Budgets.Application.Services;
using FinanceSentry.Modules.Budgets.Infrastructure.Persistence;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using FinanceSentry.Infrastructure.Persistence;

public static class BudgetsModule
{
    // The app records Budgets in the history table shared with Auth, BankSync and others; the design-time factory
    // must read the same one or `dotnet ef` cannot see which Budgets migrations ran.
    public const string MigrationsHistoryTable = "__EFMigrationsHistory";

    internal sealed class ModuleRegistrar : IModuleRegistrar
    {
        public void Register(IServiceCollection services, IConfiguration config)
            => services.AddBudgetsModule(config);
    }

    private sealed class JobRegistrar : IJobRegistrar
    {
        // Hangfire keeps recurring definitions in storage, so a schedule deployed before the job was
        // removed has to be withdrawn by name or it keeps failing on a type that no longer exists.
        public void RegisterJobs(IServiceProvider sp)
            => sp.GetRequiredService<IRecurringJobManager>().RemoveIfExists("budget-breach-detection");
    }

    public static IServiceCollection AddBudgetsModule(
        this IServiceCollection services, IConfiguration config)
    {
        services.AddUpdatedAtStamping();
        services.AddDbContext<BudgetsDbContext>(
            (sp, o) => o.UseNpgsql(config.GetConnectionString("Default")!, b => b.MigrationsHistoryTable(MigrationsHistoryTable, "public")).UseUpdatedAtStamping(sp));

        services.AddScoped<ICategoryNormalizationService, CategoryNormalizationService>();
        services.AddOptions<BudgetEstimateOptions>().BindConfiguration(BudgetEstimateOptions.SectionName);
        services.AddScoped<IBudgetEstimateService, BudgetEstimateService>();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IJobRegistrar, JobRegistrar>();

        return services;
    }
}
