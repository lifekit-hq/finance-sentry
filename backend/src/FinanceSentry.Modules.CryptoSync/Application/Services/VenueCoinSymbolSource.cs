using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.CryptoSync.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinanceSentry.Modules.CryptoSync.Application.Services;

/// <summary>
/// The crypto venues' <see cref="ICoinSymbolSource"/>, over the three records a venue leaves: holdings (a closed row
/// stays until its venue is disconnected), fills and transfers (both kept after a disconnect). A trade's base asset
/// carries no fiat flag, so an asset any holding or transfer marks as fiat is left out. The coin set is the venue map's
/// keys, so the two reads never disagree on what is a coin.
/// </summary>
public sealed class VenueCoinSymbolSource(CryptoSyncDbContext db) : ICoinSymbolSource
{
    public async Task<IReadOnlySet<string>> ReadAsync(Guid userId, CancellationToken ct = default)
        => (await ReadVenuesAsync(userId, ct)).Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);

    public async Task<IReadOnlyDictionary<string, string>> ReadVenuesAsync(Guid userId, CancellationToken ct = default)
    {
        var holdings = await db.CryptoHoldings.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(h => h.UserId == userId)
            .Select(h => new VenueRecord(h.Asset, h.IsFiat, h.Provider, h.ClosedAt ?? h.SyncedAt))
            .ToListAsync(ct);
        var flows = await db.CryptoFlowEvents.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(f => f.UserId == userId)
            .GroupBy(f => new { f.Unit, f.IsFiat, f.Provider })
            .Select(g => new VenueRecord(g.Key.Unit, g.Key.IsFiat, g.Key.Provider, g.Max(f => f.OccurredAt)))
            .ToListAsync(ct);
        var traded = await db.CryptoTrades.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(t => t.UserId == userId)
            .GroupBy(t => new { t.Asset, t.Provider })
            .Select(g => new VenueRecord(g.Key.Asset, false, g.Key.Provider, g.Max(t => t.Timestamp)))
            .ToListAsync(ct);

        var fiat = holdings.Concat(flows).Where(r => r.IsFiat).Select(r => r.Asset)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Two venues recording a coin at the same instant would otherwise pick by row order, which Postgres leaves open.
        return holdings.Concat(flows).Concat(traded)
            .Where(r => !r.IsFiat && !fiat.Contains(r.Asset))
            .Select(r => r with { Asset = r.Asset.Trim().ToUpperInvariant() })
            .Where(r => r.Asset.Length > 0)
            .GroupBy(r => r.Asset, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(r => r.At).ThenBy(r => r.Provider, StringComparer.Ordinal).First().Provider,
                StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>A venue holds and trades coins by their own symbols, so it records no price stand-in.</summary>
    public Task<IReadOnlyDictionary<string, string>> ReadPriceProxiesAsync(Guid userId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());

    private sealed record VenueRecord(string Asset, bool IsFiat, string Provider, DateTime At);
}
