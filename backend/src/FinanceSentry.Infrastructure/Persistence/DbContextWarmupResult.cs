namespace FinanceSentry.Infrastructure.Persistence;

/// <summary>
/// What <see cref="DbContextWarmup"/> did for one context: whether its model built, and the error that stopped it, if
/// any. A model that built followed by an error means the connection or the query failed.
/// </summary>
public sealed record DbContextWarmupResult(Type ContextType, bool ModelBuilt, Exception? Error, TimeSpan Elapsed);
