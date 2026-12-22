using FinanceSentry.Infrastructure.Persistence;
using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Connections;
using FinanceSentry.Infrastructure.Connections;
using FinanceSentry.Modules.BrokerageSync.Domain;
using FinanceSentry.Modules.BrokerageSync.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace FinanceSentry.Modules.BrokerageSync.Infrastructure.Persistence.Repositories;

// Reads run under the Owner filter. The scheduled syncs and the cross-module readers run with no person in
// scope, so they call the <c>…Unscoped…</c> methods, which opt out explicitly (a filtered existence check
// would find no existing rows and re-insert duplicates); the sync upsert does the same internally. Each
// opted-out query keeps its own UserId predicate (or an explicit all-active sweep).
public sealed class IBKRCredentialRepository : IIBKRCredentialRepository
{
    private readonly BrokerageSyncDbContext _context;

    public IBKRCredentialRepository(BrokerageSyncDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(IBKRCredential credential, CancellationToken ct = default)
    {
        await _context.IBKRCredentials.AddAsync(credential, ct);
    }

    public async Task<IBKRCredential?> GetByIdUnscopedAsync(Guid id, CancellationToken ct = default)
    {
        return await _context.IBKRCredentials.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .FirstOrDefaultAsync(c => c.Id == id, ct);
    }

    public async Task<IBKRCredential?> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        return await _context.IBKRCredentials
            .FirstOrDefaultAsync(c => c.UserId == userId, ct);
    }

    public async Task<IBKRCredential?> GetByUserIdUnscopedAsync(Guid userId, CancellationToken ct = default)
    {
        return await _context.IBKRCredentials.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .FirstOrDefaultAsync(c => c.UserId == userId, ct);
    }

    public async Task<IReadOnlyList<IBKRCredential>> GetAllActiveUnscopedAsync(CancellationToken ct = default)
    {
        return await _context.IBKRCredentials.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(c => c.IsActive)
            .ToListAsync(ct);
    }

    public async Task SaveHealthUnscopedAsync(Guid credentialId, ConnectionHealth health, CancellationToken ct = default)
    {
        await _context.IBKRCredentials.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(c => c.Id == credentialId)
            .ExecuteUpdateAsync(s => s.SetConnectionHealth(c => c.Health, health), ct);
    }

    public Task<bool> WriteWhileConnectedUnscopedAsync(Guid userId, Func<Task> write, CancellationToken ct = default) =>
        _context.WriteWhileHeldAsync(
            _context.IBKRCredentials.IgnoreQueryFilters([OwnerQueryFilter.Name])
                .Where(c => c.UserId == userId && c.IsActive),
            (row, token) => row.ExecuteUpdateAsync(set => set.SetProperty(c => c.IsActive, true), token),
            write,
            ct);

    public void Update(IBKRCredential credential)
    {
        _context.IBKRCredentials.UpdateChangedColumns(credential);
    }

    public void Delete(IBKRCredential credential)
    {
        _context.IBKRCredentials.Remove(credential);
    }

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        await _context.SaveChangesAsync(ct);
    }
}

public sealed class IBKRFlexCredentialRepository : IIBKRFlexCredentialRepository
{
    private readonly BrokerageSyncDbContext _context;

    public IBKRFlexCredentialRepository(BrokerageSyncDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(IBKRFlexCredential credential, CancellationToken ct = default)
    {
        await _context.IBKRFlexCredentials.AddAsync(credential, ct);
    }

    public async Task<IBKRFlexCredential?> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        return await _context.IBKRFlexCredentials
            .FirstOrDefaultAsync(c => c.UserId == userId, ct);
    }

    public async Task<IBKRFlexCredential?> GetByUserIdUnscopedAsync(Guid userId, CancellationToken ct = default)
    {
        return await _context.IBKRFlexCredentials.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .FirstOrDefaultAsync(c => c.UserId == userId, ct);
    }

    public async Task<IReadOnlyList<IBKRFlexCredential>> GetAllActiveUnscopedAsync(CancellationToken ct = default)
    {
        return await _context.IBKRFlexCredentials.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(c => c.IsActive)
            .ToListAsync(ct);
    }

    public void Update(IBKRFlexCredential credential)
    {
        _context.IBKRFlexCredentials.UpdateChangedColumns(credential);
    }

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        await _context.SaveChangesAsync(ct);
    }

    public async Task SaveLastErrorUnscopedAsync(IBKRFlexCredential credential, CancellationToken ct = default)
    {
        var lastError = credential.LastError;
        await _context.IBKRFlexCredentials.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(c => c.Id == credential.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.LastError, lastError), ct);
        _context.ChangeTracker.Clear();
    }

    public async Task SaveHealthUnscopedAsync(Guid credentialId, ConnectionHealth health, CancellationToken ct = default)
    {
        await _context.IBKRFlexCredentials.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(c => c.Id == credentialId)
            .ExecuteUpdateAsync(s => s.SetConnectionHealth(c => c.Health, health), ct);
    }
}

public sealed class InzhurCredentialRepository(BrokerageSyncDbContext context) : IInzhurCredentialRepository
{
    public async Task AddAsync(InzhurCredential credential, CancellationToken ct = default)
    {
        await context.InzhurCredentials.AddAsync(credential, ct);
    }

    public async Task<InzhurCredential?> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        return await context.InzhurCredentials
            .FirstOrDefaultAsync(c => c.UserId == userId, ct);
    }

    public async Task<InzhurCredential?> GetByUserIdUnscopedAsync(Guid userId, CancellationToken ct = default)
    {
        return await context.InzhurCredentials.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .FirstOrDefaultAsync(c => c.UserId == userId, ct);
    }

    public async Task<InzhurCredential?> GetFreshByUserIdUnscopedAsync(Guid userId, CancellationToken ct = default)
    {
        var tracked = context.InzhurCredentials.Local.FirstOrDefault(c => c.UserId == userId);
        if (tracked is null)
            return await GetByUserIdUnscopedAsync(userId, ct);

        var entry = context.Entry(tracked);
        await entry.ReloadAsync(ct);
        return entry.State == EntityState.Detached ? null : tracked;
    }

    public async Task<IReadOnlyList<InzhurCredential>> GetAllActiveUnscopedAsync(CancellationToken ct = default)
    {
        return await context.InzhurCredentials.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(c => c.Status == InzhurConnectionStatus.Active)
            .ToListAsync(ct);
    }

    public async Task SaveHealthUnscopedAsync(Guid credentialId, ConnectionHealth health, CancellationToken ct = default)
    {
        await context.InzhurCredentials.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(c => c.Id == credentialId)
            .ExecuteUpdateAsync(s => s.SetConnectionHealth(c => c.Health, health), ct);
    }

    public void Update(InzhurCredential credential)
    {
        context.InzhurCredentials.UpdateChangedColumns(credential);
    }

    public void Delete(InzhurCredential credential)
    {
        context.InzhurCredentials.Remove(credential);
    }

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        await context.SaveChangesAsync(ct);
    }
}

public sealed class BrokerageHoldingRepository : IBrokerageHoldingRepository
{
    private readonly BrokerageSyncDbContext _context;

    public BrokerageHoldingRepository(BrokerageSyncDbContext context)
    {
        _context = context;
    }

    // One INSERT ... ON CONFLICT per holding on the unique (UserId, Symbol, Provider) index: the write is atomic, so
    // two overlapping syncs of one account update the same row instead of the loser failing on the index, and no
    // read precedes it. It runs at once rather than at SaveChanges, and a holding already tracked by this context
    // is not refreshed. The DO UPDATE list mirrors BrokerageHolding.Update (cost basis follows the new quantity
    // only while an average cost is known; the instrument link is never cleared; AcquiredAt/AverageCostUsd stay),
    // plus Currency/NativeValue, which a provider that reports its own currency rewrites each sync.
    public async Task UpsertRangeAsync(IEnumerable<BrokerageHolding> holdings, CancellationToken ct = default)
    {
        foreach (var h in holdings)
        {
            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO brokerage_sync."BrokerageHoldings" AS t
                    ("Id", "UserId", "Symbol", "InstrumentType", "Quantity", "UsdValue", "SyncedAt", "Provider",
                     "AverageCostUsd", "CostBasisUsd", "AcquiredAt", "InstrumentId", "FlexAsOfDate", "Currency", "NativeValue")
                VALUES
                    ({h.Id}, {h.UserId}, {h.Symbol}, {h.InstrumentType}, {h.Quantity}, {h.UsdValue}, {h.SyncedAt}, {h.Provider},
                     {h.AverageCostUsd}, {h.CostBasisUsd}, {h.AcquiredAt}, {h.InstrumentId}, {h.FlexAsOfDate}, {h.Currency}, {h.NativeValue})
                ON CONFLICT ("UserId", "Symbol", "Provider") DO UPDATE SET
                    "Quantity" = EXCLUDED."Quantity",
                    "UsdValue" = EXCLUDED."UsdValue",
                    "Currency" = EXCLUDED."Currency",
                    "NativeValue" = EXCLUDED."NativeValue",
                    "SyncedAt" = EXCLUDED."SyncedAt",
                    "FlexAsOfDate" = EXCLUDED."FlexAsOfDate",
                    "InstrumentId" = COALESCE(EXCLUDED."InstrumentId", t."InstrumentId"),
                    "CostBasisUsd" = CASE WHEN t."AverageCostUsd" IS NOT NULL
                                          THEN ROUND(t."AverageCostUsd" * EXCLUDED."Quantity", 4)
                                          ELSE t."CostBasisUsd" END
                """,
                ct);
        }
    }

    public async Task<IReadOnlyList<BrokerageHolding>> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        return await _context.BrokerageHoldings
            .Where(h => h.UserId == userId)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<BrokerageHolding>> GetByUserIdUnscopedAsync(Guid userId, CancellationToken ct = default)
    {
        return await _context.BrokerageHoldings.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(h => h.UserId == userId)
            .ToListAsync(ct);
    }

    public void RemoveRange(IEnumerable<BrokerageHolding> holdings)
    {
        _context.BrokerageHoldings.RemoveRange(holdings);
    }

    public async Task RemoveStaleUnscopedAsync(
        IReadOnlyCollection<BrokerageHolding> stale, DateTime notRefreshedAfter, CancellationToken ct = default)
    {
        var ids = stale.Select(h => h.Id).ToList();
        await _context.BrokerageHoldings.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(h => ids.Contains(h.Id) && h.SyncedAt <= notRefreshedAfter)
            .ExecuteDeleteAsync(ct);

        // The rows are gone or another sync's: either way the next save must not write them.
        foreach (var holding in stale)
            _context.Entry(holding).State = EntityState.Detached;
    }

    public async Task DeleteByUserIdAndProviderAsync(Guid userId, string provider, CancellationToken ct = default)
    {
        await _context.BrokerageHoldings
            .Where(h => h.UserId == userId && h.Provider == provider)
            .ExecuteDeleteAsync(ct);
    }

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        await _context.SaveChangesAsync(ct);
    }
}

public sealed class BrokerageTradeRepository : IBrokerageTradeRepository
{
    private readonly BrokerageSyncDbContext _context;

    public BrokerageTradeRepository(BrokerageSyncDbContext context)
    {
        _context = context;
    }

    public async Task<BrokerageTrade?> GetByExecutionIdUnscopedAsync(
        Guid userId, string provider, string ibExecutionId, CancellationToken ct = default)
    {
        return await _context.BrokerageTrades.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .FirstOrDefaultAsync(
                t => t.UserId == userId && t.Provider == provider && t.IbExecutionId == ibExecutionId,
                ct);
    }

    public async Task AddAsync(BrokerageTrade trade, CancellationToken ct = default)
    {
        await _context.BrokerageTrades.AddAsync(trade, ct);
    }

    public void Update(BrokerageTrade trade)
    {
        _context.BrokerageTrades.UpdateChangedColumns(trade);
    }

    public async Task<IReadOnlyList<BrokerageTrade>> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        return await _context.BrokerageTrades
            .Where(t => t.UserId == userId)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<BrokerageTrade>> GetByUserIdUnscopedAsync(Guid userId, CancellationToken ct = default)
    {
        return await _context.BrokerageTrades.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(t => t.UserId == userId)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<BrokerageTrade>> GetBySymbolUnscopedAsync(
        Guid userId, string symbol, CancellationToken ct = default)
    {
        var upper = symbol.ToUpperInvariant();
        return await _context.BrokerageTrades.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(t => t.UserId == userId && t.Symbol.ToUpper() == upper)
            .ToListAsync(ct);
    }

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        await _context.SaveChangesAsync(ct);
    }
}

public sealed class BrokerageCashTransactionRepository : IBrokerageCashTransactionRepository
{
    private readonly BrokerageSyncDbContext _context;

    public BrokerageCashTransactionRepository(BrokerageSyncDbContext context)
    {
        _context = context;
    }

    public async Task<BrokerageCashTransaction?> GetByIdempotencyKeyUnscopedAsync(
        Guid userId, string provider, string idempotencyKey, CancellationToken ct = default)
    {
        return await _context.BrokerageCashTransactions.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .FirstOrDefaultAsync(
                c => c.UserId == userId && c.Provider == provider && c.IdempotencyKey == idempotencyKey,
                ct);
    }

    public async Task AddAsync(BrokerageCashTransaction transaction, CancellationToken ct = default)
    {
        await _context.BrokerageCashTransactions.AddAsync(transaction, ct);
    }

    public async Task<IReadOnlyList<BrokerageCashTransaction>> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        return await _context.BrokerageCashTransactions
            .Where(c => c.UserId == userId)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<BrokerageCashTransaction>> GetBySymbolUnscopedAsync(
        Guid userId, string symbol, CancellationToken ct = default)
    {
        var upper = symbol.ToUpperInvariant();
        return await _context.BrokerageCashTransactions.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(c => c.UserId == userId && c.Symbol != null && c.Symbol.ToUpper() == upper)
            .ToListAsync(ct);
    }

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        await _context.SaveChangesAsync(ct);
    }
}

public sealed class BrokerageInstrumentRepository : IBrokerageInstrumentRepository
{
    private readonly BrokerageSyncDbContext _context;

    public BrokerageInstrumentRepository(BrokerageSyncDbContext context)
    {
        _context = context;
    }

    public async Task<BrokerageInstrument?> GetByConidUnscopedAsync(
        Guid userId, string provider, long conid, CancellationToken ct = default)
    {
        return await _context.BrokerageInstruments.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .FirstOrDefaultAsync(
                i => i.UserId == userId && i.Provider == provider && i.Conid == conid,
                ct);
    }

    public async Task<BrokerageInstrument?> GetByIdAsync(Guid userId, Guid id, CancellationToken ct = default)
    {
        return await _context.BrokerageInstruments
            .FirstOrDefaultAsync(i => i.UserId == userId && i.Id == id, ct);
    }

    public async Task<IReadOnlyList<BrokerageInstrument>> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        return await _context.BrokerageInstruments
            .Where(i => i.UserId == userId)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<BrokerageInstrument>> GetByUserIdUnscopedAsync(Guid userId, CancellationToken ct = default)
    {
        return await _context.BrokerageInstruments.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(i => i.UserId == userId)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<BrokerageInstrument>> GetBySymbolUnscopedAsync(
        Guid userId, string symbol, CancellationToken ct = default)
    {
        var upper = symbol.ToUpperInvariant();
        return await _context.BrokerageInstruments.IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(i => i.UserId == userId && i.Symbol.ToUpper() == upper)
            .ToListAsync(ct);
    }

    public async Task AddAsync(BrokerageInstrument instrument, CancellationToken ct = default)
    {
        await _context.BrokerageInstruments.AddAsync(instrument, ct);
    }

    public void Update(BrokerageInstrument instrument)
    {
        _context.BrokerageInstruments.UpdateChangedColumns(instrument);
    }

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        await _context.SaveChangesAsync(ct);
    }
}
