namespace FinanceSentry.Modules.Agent.Infrastructure;

using Microsoft.EntityFrameworkCore;

/// <summary>
/// Persistence slot of the finance agent (feature 040). Schema <c>agent</c>, history table
/// <c>__ef_migrations_history_agent</c>. It maps no table: the in-app chat's conversations and messages were
/// dropped by M002. The context stays so M002's Down can recreate them and the history table keeps its owner.
/// It holds no per-person rows, so it is a plain context, not an owner-scoped one.
/// </summary>
public class AgentDbContext(DbContextOptions<AgentDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.HasDefaultSchema("agent");
}
