namespace FinanceSentry.Modules.Budgets.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

/// <summary>
/// Persistence slot of the budgets module. Schema <c>budgets</c>. It maps no table: the hand-set budget rows were
/// dropped by M004. The context stays so M004's Down can recreate them and the history table keeps its owner.
/// It holds no per-person rows, so it is a plain context, not an owner-scoped one.
/// </summary>
public class BudgetsDbContext(DbContextOptions<BudgetsDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.HasDefaultSchema("budgets");
}
