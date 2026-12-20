namespace FinanceSentry.Modules.Alerts.Infrastructure.Persistence;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Connections;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// Reads the daily sync record and computes each subject's streak. Its callers include MCP, which has no person in scope,
/// so it opts out of the Owner filter and scopes by the user it is given.
/// </summary>
public sealed class SyncStreakReader(AlertsDbContext db) : ISyncStreakReader
{
    public async Task<IReadOnlyList<SyncStreakEntry>> GetAsync(
        Guid userId, IReadOnlyList<ConnectionHealthEntry> subjects, DateOnly today, CancellationToken ct = default)
    {
        var rows = await db.SyncDays.IgnoreQueryFilters([OwnerQueryFilter.Name]).AsNoTracking()
            .Where(r => r.UserId == userId && r.Day <= today)
            .ToListAsync(ct);

        return
        [
            .. subjects.Select(s => new SyncStreakEntry(
                s.Provider,
                s.Kind,
                s.Id,
                SyncStreakCalculator.Compute(
                    rows.Where(r => r.Provider == s.Provider && r.Kind == s.Kind && r.SubjectId == s.Id)
                        .Select(r => new SyncDay(r.Day, r.Succeeded, r.ConsentLapse, r.OwnerActionCode)),
                    today))),
        ];
    }
}
