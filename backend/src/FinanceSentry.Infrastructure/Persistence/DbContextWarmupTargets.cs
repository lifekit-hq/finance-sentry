namespace FinanceSentry.Infrastructure.Persistence;

/// <summary>The database context types <see cref="DbContextWarmup"/> warms, in the order the host registered them.</summary>
public sealed record DbContextWarmupTargets(IReadOnlyList<Type> ContextTypes);
