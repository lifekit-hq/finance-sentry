namespace FinanceSentry.Modules.Research.Infrastructure.Persistence;

using FinanceSentry.Infrastructure.Persistence;
using FinanceSentry.Modules.Research.Application.Services.Fundamentals;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Fundamentals;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// <see cref="IFundamentalsHistoryStore"/> over <c>research.fundamental_facts</c>. A singleton like the chain that
/// calls it, so each call opens its own scope and context, apart from the caller's unit of work. A read that changes
/// nothing writes nothing: the chain calls it on every read of a ticker the source serves, cache hits included.
/// </summary>
public sealed class FundamentalsHistoryStore(IServiceScopeFactory scopes, TimeProvider clock) : IFundamentalsHistoryStore
{
    public async Task<IReadOnlyList<FundamentalFact>> KeepAsync(
        string provider, string ticker, IReadOnlyList<FundamentalFact> served, CancellationToken ct)
    {
        // A source that lists one period twice puts the fact it prefers first, as the chain reads it.
        var latest = served
            .GroupBy(Key)
            .Select(g => g.First())
            .ToList();
        var servedKeys = latest.Select(Key).ToHashSet();

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ResearchDbContext>();

        // Two reads of a new ticker at once both find no row and both insert; the loser's second pass finds the
        // winner's rows and has nothing left to add. Each pass starts from an empty tracker: a lost save can leave
        // inserts of an earlier batch tracked as added, and they would be inserted again.
        return await ConcurrentWrites.RetryOnUniqueViolationAsync(async () =>
        {
            db.ChangeTracker.Clear();
            var stored = await db.StoredFundamentalFacts
                .Where(r => r.Provider == provider && r.Ticker == ticker)
                .ToListAsync(ct);
            var byKey = stored.ToDictionary(Key);

            foreach (var fact in latest)
            {
                var servedAt = fact.SourceProvenance?.IngestedAt ?? clock.GetUtcNow();
                if (!byKey.TryGetValue(Key(fact), out var row))
                {
                    db.StoredFundamentalFacts.Add(StoredFundamentalFact.From(provider, ticker, fact, servedAt));
                }
                else if (row.DiffersFrom(fact))
                {
                    row.Overwrite(fact, servedAt);
                }
            }

            if (db.ChangeTracker.HasChanges())
            {
                await db.SaveChangesAsync(ct);
            }

            return stored
                .Where(r => !servedKeys.Contains(Key(r)))
                .Select(r => r.ToFact())
                .ToList();
        });
    }

    private static (string Concept, string FiscalPeriod, DateOnly PeriodEnd) Key(FundamentalFact fact)
        => (fact.Concept, fact.FiscalPeriod ?? string.Empty, fact.PeriodEnd);

    private static (string Concept, string FiscalPeriod, DateOnly PeriodEnd) Key(StoredFundamentalFact row)
        => (row.Concept, row.FiscalPeriod, row.PeriodEnd);
}
