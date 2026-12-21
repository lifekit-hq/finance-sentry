using FinanceSentry.Infrastructure.Persistence;
using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Connections;
using FinanceSentry.Infrastructure.Connections;
using FinanceSentry.Modules.CryptoSync.Domain;
using FinanceSentry.Modules.CryptoSync.Domain.Interfaces;
using FinanceSentry.Modules.CryptoSync.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace FinanceSentry.Modules.CryptoSync.Infrastructure.Persistence.Repositories;

// Reads run under the Owner filter. The scheduled syncs and the cross-module readers run with no person in
// scope, so they call the <c>…Unscoped…</c> methods, which opt out explicitly (a filtered existence check
// would find no existing rows and re-insert duplicates); the sync upsert and trade dedup do the same
// internally. Each opted-out query keeps its own UserId predicate (or an explicit all-active sweep).
public sealed class ExchangeCredentialRepository(CryptoSyncDbContext context) : IExchangeCredentialRepository
{
    private readonly CryptoSyncDbContext _context = context;

    public async Task AddAsync(ExchangeCredential credential, CancellationToken ct = default)
    {
        await _context.ExchangeCredentials.AddAsync(credential, ct);
    }

    public async Task<ExchangeCredential?> GetAsync(Guid userId, string provider, CancellationToken ct = default)
    {
        return await _context.ExchangeCredentials
            .FirstOrDefaultAsync(c => c.UserId == userId && c.Provider == provider, ct);
    }

    public async Task<ExchangeCredential?> GetUnscopedAsync(Guid userId, string provider, CancellationToken ct = default)
    {
        return await _context.ExchangeCredentials.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .FirstOrDefaultAsync(c => c.UserId == userId && c.Provider == provider, ct);
    }

    public async Task<IReadOnlyList<ExchangeCredential>> GetAllActiveUnscopedAsync(string provider, CancellationToken ct = default)
    {
        return await _context.ExchangeCredentials.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(c => c.IsActive && c.Provider == provider)
            .ToListAsync(ct);
    }

    public async Task SaveHealthUnscopedAsync(Guid credentialId, ConnectionHealth health, CancellationToken ct = default)
    {
        await _context.ExchangeCredentials.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(c => c.Id == credentialId)
            .ExecuteUpdateAsync(s => s.SetConnectionHealth(c => c.Health, health), ct);
    }

    public Task<bool> WriteWhileConnectedUnscopedAsync(Guid userId, string provider, Func<Task> write, CancellationToken ct = default) =>
        _context.WriteWhileHeldAsync(
            _context.ExchangeCredentials.IgnoreQueryFilters([OwnerQueryFilter.Name])
                .Where(c => c.UserId == userId && c.Provider == provider && c.IsActive),
            (row, token) => row.ExecuteUpdateAsync(set => set.SetProperty(c => c.IsActive, true), token),
            write,
            ct);

    public void Update(ExchangeCredential credential)
    {
        _context.ExchangeCredentials.UpdateChangedColumns(credential);
    }

    public void Delete(ExchangeCredential credential)
    {
        _context.ExchangeCredentials.Remove(credential);
    }

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        await _context.SaveChangesAsync(ct);
    }
}

public sealed class CryptoHoldingRepository(CryptoSyncDbContext context) : ICryptoHoldingRepository
{
    private readonly CryptoSyncDbContext _context = context;

    // One INSERT ... ON CONFLICT per holding on the unique (UserId, Provider, Asset) index: the write is atomic, so
    // two overlapping syncs of one venue update the same row instead of the loser failing on the index, and no read
    // precedes it. It runs at once rather than at SaveChanges, and a holding already tracked by this context is not
    // refreshed. The DO UPDATE list mirrors CryptoHolding.Update (a reappearing asset reopens its row; cost basis,
    // cursor and ledger columns are left alone).
    public async Task UpsertRangeAsync(IReadOnlyList<CryptoHolding> holdings, CancellationToken ct = default)
    {
        foreach (var h in holdings)
        {
            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO crypto_sync."CryptoHoldings"
                    ("Id", "UserId", "Provider", "Asset", "FreeQuantity", "LockedQuantity", "UsdValue", "IsFiat", "SyncedAt", "TradeCount")
                VALUES
                    ({h.Id}, {h.UserId}, {h.Provider}, {h.Asset}, {h.FreeQuantity}, {h.LockedQuantity}, {h.UsdValue}, {h.IsFiat}, {h.SyncedAt}, {h.TradeCount})
                ON CONFLICT ("UserId", "Provider", "Asset") DO UPDATE SET
                    "FreeQuantity" = EXCLUDED."FreeQuantity",
                    "LockedQuantity" = EXCLUDED."LockedQuantity",
                    "UsdValue" = EXCLUDED."UsdValue",
                    "IsFiat" = EXCLUDED."IsFiat",
                    "SyncedAt" = EXCLUDED."SyncedAt",
                    "ClosedAt" = NULL
                """,
                ct);
        }
    }

    public async Task<IReadOnlyList<CryptoHolding>> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        return await _context.CryptoHoldings
            .Where(h => h.UserId == userId && h.ClosedAt == null)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<CryptoHolding>> GetByUserIdUnscopedAsync(Guid userId, CancellationToken ct = default)
    {
        return await _context.CryptoHoldings.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(h => h.UserId == userId && h.ClosedAt == null)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<CryptoHolding>> GetByUserAndProviderUnscopedAsync(
        Guid userId, string provider, CancellationToken ct = default)
    {
        return await _context.CryptoHoldings.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(h => h.UserId == userId && h.Provider == provider && h.ClosedAt == null)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<CryptoHolding>> GetAllByUserAndProviderAsync(
        Guid userId, string provider, CancellationToken ct = default)
    {
        return await _context.CryptoHoldings
            .Where(h => h.UserId == userId && h.Provider == provider)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<CryptoHolding>> GetAllByUserAndProviderUnscopedAsync(
        Guid userId, string provider, CancellationToken ct = default)
    {
        return await _context.CryptoHoldings.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(h => h.UserId == userId && h.Provider == provider)
            .ToListAsync(ct);
    }

    // The stamp doubles as the marker of which rows this call closed: the WHERE keeps only open rows, so every row
    // carrying it was closed here. The columns mirror CryptoHolding.Close.
    public async Task<IReadOnlySet<string>> CloseMissingUnscopedAsync(
        Guid userId, string provider, IReadOnlyCollection<string> freshAssets, DateTime notRefreshedAfter, CancellationToken ct = default)
    {
        var fresh = freshAssets.ToList();
        var stamp = DateTime.UtcNow;
        var holdings = _context.CryptoHoldings.IgnoreQueryFilters([OwnerQueryFilter.Name]);

        await holdings
            .Where(h => h.UserId == userId && h.Provider == provider && h.ClosedAt == null
                && h.SyncedAt <= notRefreshedAfter && !fresh.Contains(h.Asset))
            .ExecuteUpdateAsync(
                s => s.SetProperty(h => h.FreeQuantity, 0m)
                    .SetProperty(h => h.LockedQuantity, 0m)
                    .SetProperty(h => h.UsdValue, 0m)
                    .SetProperty(h => h.SyncedAt, stamp)
                    .SetProperty(h => h.ClosedAt, (DateTime?)stamp),
                ct);

        var closed = await holdings
            .AsNoTracking()
            .Where(h => h.UserId == userId && h.Provider == provider && h.ClosedAt == stamp)
            .Select(h => h.Asset)
            .ToListAsync(ct);
        return closed.ToHashSet(StringComparer.Ordinal);
    }

    public void RemoveRange(IEnumerable<CryptoHolding> holdings)
    {
        _context.CryptoHoldings.RemoveRange(holdings);
    }

    public async Task DeleteByUserAndProviderAsync(Guid userId, string provider, CancellationToken ct = default)
    {
        await _context.CryptoHoldings
            .Where(h => h.UserId == userId && h.Provider == provider)
            .ExecuteDeleteAsync(ct);
    }

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        await _context.SaveChangesAsync(ct);
    }
}

public sealed class CryptoTradeRepository(CryptoSyncDbContext context) : ICryptoTradeRepository
{
    private readonly CryptoSyncDbContext _context = context;

    // One INSERT ... ON CONFLICT DO NOTHING per fill on the unique (UserId, Provider, TradeId) index, with no read
    // before it: two overlapping walks of one venue record each fill once instead of the loser failing the sync's
    // whole save on the index. It runs at once rather than at SaveChanges.
    public async Task AddNewAsync(
        Guid userId, string provider, IReadOnlyList<CryptoTrade> trades, CancellationToken ct = default)
    {
        foreach (var trade in trades.DistinctBy(t => t.TradeId, StringComparer.Ordinal))
        {
            var t = CryptoTradeRecord.Create(userId, provider, trade);
            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO crypto_sync."CryptoTrades"
                    ("Id", "UserId", "Provider", "TradeId", "Asset", "QuoteAsset", "Quantity", "PriceUsd",
                     "QuoteQuantityUsd", "IsBuyer", "Fee", "FeeAsset", "FeeUsd", "Timestamp", "RecordedAt")
                VALUES
                    ({t.Id}, {t.UserId}, {t.Provider}, {t.TradeId}, {t.Asset}, {t.QuoteAsset}, {t.Quantity}, {t.PriceUsd},
                     {t.QuoteQuantityUsd}, {t.IsBuyer}, {t.Fee}, {t.FeeAsset}, {t.FeeUsd}, {t.Timestamp}, {t.RecordedAt})
                ON CONFLICT ("UserId", "Provider", "TradeId") DO NOTHING
                """,
                ct);
        }
    }
}

public sealed class CryptoFlowEventRepository(CryptoSyncDbContext context) : ICryptoFlowEventRepository
{
    private readonly CryptoSyncDbContext _context = context;

    // As CryptoTradeRepository.AddNewAsync, on the unique (UserId, Provider, ProviderType, EventId) index.
    public async Task AddNewUnscopedAsync(
        Guid userId, string provider, IReadOnlyList<CryptoFlow> flows, DateTime recordedAt, CancellationToken ct = default)
    {
        foreach (var flow in flows.DistinctBy(f => (f.ProviderType, f.EventId)))
        {
            var e = CryptoFlowEvent.Create(userId, provider, flow, recordedAt);
            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO crypto_sync."CryptoFlowEvents"
                    ("Id", "UserId", "Provider", "EventId", "ProviderType", "OccurredAt", "Amount", "Unit", "IsFiat",
                     "UnitPriceUsd", "Fee", "FeeUnit", "CounterpartyRef", "Status", "TxRef", "Network", "RecordedAt")
                VALUES
                    ({e.Id}, {e.UserId}, {e.Provider}, {e.EventId}, {e.ProviderType}, {e.OccurredAt}, {e.Amount}, {e.Unit},
                     {e.IsFiat}, {e.UnitPriceUsd}, {e.Fee}, {e.FeeUnit}, {e.CounterpartyRef}, {e.Status}, {e.TxRef},
                     {e.Network}, {e.RecordedAt})
                ON CONFLICT ("UserId", "Provider", "ProviderType", "EventId") DO NOTHING
                """,
                ct);
        }
    }
}
