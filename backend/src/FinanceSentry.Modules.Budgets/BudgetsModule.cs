namespace FinanceSentry.Modules.Budgets;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Budgets.Application.Estimates;
using FinanceSentry.Modules.Budgets.Application.Services;
using FinanceSentry.Modules.Budgets.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using FinanceSentry.Infrastructure.Persistence;

public static class BudgetsModule
{
    internal sealed class ModuleRegistrar : IModuleRegistrar
    {
        public void Register(IServiceCollection services, IConfiguration config)
            => services.AddBudgetsModule(config);
    }

    public static IServiceCollection AddBudgetsModule(
        this IServiceCollection services, IConfiguration config)
    {
        services.AddUpdatedAtStamping();
        services.AddDbContext<BudgetsDbContext>(
            (sp, o) => o.UseNpgsql(config.GetConnectionString("Default")!, b => b.MigrationsHistoryTable("__EFMigrationsHistory", "public")).UseUpdatedAtStamping(sp));
        services.AddOwnedRowEraser<BudgetsDbContext>("Budgets");
        services.AddOwnedRowExporter<BudgetsDbContext>("Budgets");

        services.AddScoped<ICategoryNormalizationService, CategoryNormalizationService>();
        services.AddOptions<BudgetEstimateOptions>().BindConfiguration(BudgetEstimateOptions.SectionName);
        services.AddScoped<IBudgetEstimateService, BudgetEstimateService>();

        services.TryAddSingleton(TimeProvider.System);

        return services;
    }
}
