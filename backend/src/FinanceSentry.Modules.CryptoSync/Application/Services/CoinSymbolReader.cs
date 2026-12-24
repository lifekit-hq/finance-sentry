using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.CryptoSync.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinanceSentry.Modules.CryptoSync.Application.Services;

/// <summary>
/// <see cref="ICoinSymbolReader"/> over the three records a venue leaves: holdings (a closed row stays until its venue
/// is disconnected), fills and transfers (both kept after a disconnect). A trade's base asset carries no fiat flag, so
/// an asset any holding or transfer marks as fiat is left out.
/// </summary>
public sealed class CoinSymbolReader(CryptoSyncDbContext db) : ICoinSymbolReader
{
    public async Task<IReadOnlySet<string>> ReadAsync(Guid userId, CancellationToken ct = default)
    {
        var holdings = await db.CryptoHoldings.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(h => h.UserId == userId)
            .Select(h => new { h.Asset, h.IsFiat })
            .Distinct()
            .ToListAsync(ct);
        var flows = await db.CryptoFlowEvents.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(f => f.UserId == userId)
            .Select(f => new { Asset = f.Unit, f.IsFiat })
            .Distinct()
            .ToListAsync(ct);
        var traded = await db.CryptoTrades.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(t => t.UserId == userId)
            .Select(t => t.Asset)
            .Distinct()
            .ToListAsync(ct);

        var fiat = holdings.Concat(flows).Where(a => a.IsFiat).Select(a => a.Asset)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return holdings.Concat(flows).Where(a => !a.IsFiat).Select(a => a.Asset)
            .Concat(traded)
            .Where(a => !fiat.Contains(a))
            .Select(a => a.Trim().ToUpperInvariant())
            .Where(a => a.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
