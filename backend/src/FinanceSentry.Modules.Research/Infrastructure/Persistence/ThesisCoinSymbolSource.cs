namespace FinanceSentry.Modules.Research.Infrastructure.Persistence;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research.Domain;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// The theses' <see cref="ICoinSymbolSource"/>: every ticker the owner recorded as a coin on a thesis
/// (<see cref="InvestmentThesis.SubjectIsCoin"/>), so a coin no crypto venue of theirs ever recorded still reads its
/// dollar pair, and every ticker the owner gave a price stand-in (<see cref="InvestmentThesis.PriceProxyTicker"/>). A
/// live thesis speaks for its ticker. A thesis closed or deleted keeps speaking through its journal (the last version
/// its audited events carry) for a ticker no live thesis holds: confirming a close deletes the thesis before its
/// <c>Closed</c> event is stamped, and a pending event of a deleted thesis is still backfilled. A ticker two theses
/// give different stand-ins reads the one saved last.
/// </summary>
public sealed class ThesisCoinSymbolSource(ResearchDbContext db) : ICoinSymbolSource
{
    public async Task<IReadOnlySet<string>> ReadAsync(Guid userId, CancellationToken ct = default)
        => (await ReadSpokenVersionsAsync(userId, ct))
            .Where(v => v.SubjectIsCoin)
            .Select(v => v.Ticker)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>A thesis records no venue: a coin only a thesis names has nowhere it was bought or sold.</summary>
    public Task<IReadOnlyDictionary<string, string>> ReadVenuesAsync(Guid userId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());

    public async Task<IReadOnlyDictionary<string, string>> ReadPriceProxiesAsync(Guid userId, CancellationToken ct = default)
        => (await ReadSpokenVersionsAsync(userId, ct))
            .Where(v => v.PriceProxy is not null)
            .GroupBy(v => v.Ticker, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.MaxBy(v => v.SavedAt)!.PriceProxy!, StringComparer.OrdinalIgnoreCase);

    /// <summary>Every live thesis, and the last journaled version of each closed one whose ticker no live thesis holds.</summary>
    private async Task<IReadOnlyList<SpokenVersion>> ReadSpokenVersionsAsync(Guid userId, CancellationToken ct)
    {
        var live = await db.Theses.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(t => t.UserId == userId)
            .Select(t => new { t.Id, t.Ticker, t.SubjectIsCoin, t.PriceProxyTicker, t.UpdatedAt })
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
                .Select(e => (Version: e.Audit!.New ?? e.Audit.Prior, e.Timestamp))
                .LastOrDefault(v => v.Version is not null))
            .Where(v => v.Version is not null);

        var closed = lastVersions
            .Select(v => new SpokenVersion(
                Normalize(v.Version!.Ticker), v.Version.SubjectIsCoin == true, Proxy(v.Version.PriceProxyTicker), v.Timestamp))
            .Where(v => !liveTickers.Contains(v.Ticker));

        return live
            .Select(t => new SpokenVersion(Normalize(t.Ticker), t.SubjectIsCoin, Proxy(t.PriceProxyTicker), t.UpdatedAt))
            .Concat(closed)
            .Where(v => v.Ticker.Length > 0)
            .ToList();
    }

    private static string Normalize(string ticker) => ticker.Trim().ToUpperInvariant();

    private static string? Proxy(string? proxy) => string.IsNullOrWhiteSpace(proxy) ? null : Normalize(proxy);

    private sealed record SpokenVersion(string Ticker, bool SubjectIsCoin, string? PriceProxy, DateTimeOffset SavedAt);
}
