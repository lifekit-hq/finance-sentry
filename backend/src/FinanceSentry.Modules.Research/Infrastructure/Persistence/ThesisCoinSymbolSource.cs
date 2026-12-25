namespace FinanceSentry.Modules.Research.Infrastructure.Persistence;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research.Domain;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// The theses' <see cref="ICoinSymbolSource"/>: every ticker the owner recorded as a coin on a thesis
/// (<see cref="InvestmentThesis.SubjectIsCoin"/>), so a coin no crypto venue of theirs ever recorded still reads its
/// dollar pair. A live thesis speaks for its ticker. A thesis closed or deleted keeps speaking through its journal (the
/// last version its audited events carry) for a ticker no live thesis holds: confirming a close deletes the thesis
/// before its <c>Closed</c> event is stamped, and a pending event of a deleted thesis is still backfilled.
/// </summary>
public sealed class ThesisCoinSymbolSource(ResearchDbContext db) : ICoinSymbolSource
{
    public async Task<IReadOnlySet<string>> ReadAsync(Guid userId, CancellationToken ct = default)
    {
        var live = await db.Theses.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(t => t.UserId == userId)
            .Select(t => new { t.Id, t.Ticker, t.SubjectIsCoin })
            .ToListAsync(ct);
        var liveIds = live.Select(t => t.Id).ToList();
        var liveTickers = live.Select(t => Normalize(t.Ticker)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var journaled = await db.ThesisEvents.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(e => e.UserId == userId
                && e.SubjectType == ThesisSubjectType.Thesis
                && e.Audit != null
                && !liveIds.Contains(e.SubjectId))
            .Select(e => new { e.SubjectId, e.Timestamp, e.Audit })
            .ToListAsync(ct);

        var lastVersions = journaled
            .GroupBy(e => e.SubjectId)
            .Select(g => g.OrderBy(e => e.Timestamp)
                .Select(e => e.Audit!.New ?? e.Audit.Prior)
                .LastOrDefault(v => v is not null));

        return live.Where(t => t.SubjectIsCoin).Select(t => Normalize(t.Ticker))
            .Concat(lastVersions
                .Where(v => v?.SubjectIsCoin == true)
                .Select(v => Normalize(v!.Ticker))
                .Where(t => !liveTickers.Contains(t)))
            .Where(t => t.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>A thesis records no venue: a coin only a thesis names has nowhere it was bought or sold.</summary>
    public Task<IReadOnlyDictionary<string, string>> ReadVenuesAsync(Guid userId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());

    private static string Normalize(string ticker) => ticker.Trim().ToUpperInvariant();
}
