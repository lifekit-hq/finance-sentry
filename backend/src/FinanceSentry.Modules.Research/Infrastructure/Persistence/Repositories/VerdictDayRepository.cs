namespace FinanceSentry.Modules.Research.Infrastructure.Persistence.Repositories;

using FinanceSentry.Core.Auth;
using FinanceSentry.Modules.Research.Domain.Repositories;
using FinanceSentry.Modules.Research.Domain.Scoring;
using Microsoft.EntityFrameworkCore;

public sealed class VerdictDayRepository(ResearchDbContext db) : IVerdictDayRepository
{
    public async Task UpsertUnscopedAsync(VerdictDay row, CancellationToken ct = default)
    {
        try
        {
            var existing = await db.VerdictDays
                .IgnoreQueryFilters([OwnerQueryFilter.Name])
                .FirstOrDefaultAsync(v => v.UserId == row.UserId && v.Ticker == row.Ticker && v.AsOf == row.AsOf, ct);
            if (existing is null)
            {
                db.VerdictDays.Add(row);
            }
            else
            {
                existing.Word = row.Word;
                existing.RuleId = row.RuleId;
                existing.RulesVersion = row.RulesVersion;
                existing.BusinessScore = row.BusinessScore;
                existing.PriceTag = row.PriceTag;
                existing.Origin = row.Origin;
                existing.Readings = row.Readings;
                existing.RecordedAt = row.RecordedAt;
            }

            await db.SaveChangesAsync(ct);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    public async Task<IReadOnlyList<VerdictDay>> ListUnscopedAsync(Guid userId, DateOnly from, DateOnly to, CancellationToken ct = default)
        => await db.VerdictDays.AsNoTracking()
            .IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(v => v.UserId == userId && v.AsOf >= from && v.AsOf <= to)
            .OrderBy(v => v.AsOf).ThenBy(v => v.Ticker)
            .ToListAsync(ct);
}
