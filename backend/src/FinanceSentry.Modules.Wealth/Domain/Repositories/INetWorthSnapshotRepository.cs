namespace FinanceSentry.Modules.Wealth.Domain.Repositories;

public interface INetWorthSnapshotRepository
{
    Task PersistAsync(NetWorthSnapshot snapshot, CancellationToken ct = default);

    /// <summary>
    /// Inserts the snapshot, or refreshes in place the existing row for the same (user, date) — a
    /// day's snapshot is refreshed throughout the day rather than frozen at first write.
    /// A single INSERT ... ON CONFLICT, which the Owner query filter does not touch: the snapshot job writes with no person in scope.
    /// A snapshot whose <c>TakenAt</c> is older than the stored row's leaves that row as it is.
    /// </summary>
    Task UpsertAsync(NetWorthSnapshot snapshot, CancellationToken ct = default);

    /// <summary>
    /// <see cref="UpsertAsync"/> plus the snapshot's per-source rows, in one transaction. The rows' <c>SnapshotId</c>
    /// is ignored: it is the Id the snapshot row has after the upsert, which an existing day keeps. They replace
    /// whatever rows that snapshot had, so a refresh never leaves a source from an earlier run beside the new
    /// figures; an empty list leaves the snapshot with none. A snapshot older than the stored one changes nothing, its
    /// sources included: the stored row and its sources stay as they are.
    /// </summary>
    Task UpsertWithSourcesAsync(NetWorthSnapshot snapshot, IReadOnlyList<NetWorthSnapshotSource> sources, CancellationToken ct = default);

    Task<bool> ExistsAsync(Guid userId, DateOnly snapshotDate, CancellationToken ct = default);
    Task<NetWorthSnapshot?> GetLatestByUserIdAsync(Guid userId, CancellationToken ct = default);

    /// <summary>The user's latest snapshot, for the startup catch-up. Opts out of the Owner query filter.</summary>
    Task<NetWorthSnapshot?> GetLatestByUserIdUnscopedAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Latest snapshot strictly before <paramref name="date"/> — the carry-forward baseline.
    /// Opts out of the Owner query filter.</summary>
    Task<NetWorthSnapshot?> GetLatestBeforeUnscopedAsync(Guid userId, DateOnly date, CancellationToken ct = default);

    /// <summary>
    /// Whether any snapshot strictly before <paramref name="date"/> recorded a non-zero figure for the sleeve
    /// (<c>banking</c>, <c>brokerage</c> or <c>crypto</c>): a sleeve that has held value is not an empty one, so a
    /// zero carried forward for it is a failed read rather than a connection that was never made. Opts out of the
    /// Owner query filter.
    /// </summary>
    Task<bool> SleeveHeldValueBeforeUnscopedAsync(Guid userId, string sleeveId, DateOnly date, CancellationToken ct = default);
    Task<IReadOnlyList<NetWorthSnapshot>> GetByUserIdAsync(Guid userId, DateOnly? from, DateOnly? to, CancellationToken ct = default);

    /// <summary>The user's snapshots in the range, for the cross-module brokerage history reader.
    /// Opts out of the Owner query filter.</summary>
    Task<IReadOnlyList<NetWorthSnapshot>> GetByUserIdUnscopedAsync(Guid userId, DateOnly? from, DateOnly? to, CancellationToken ct = default);

    /// <summary>
    /// The per-source rows of the user's given snapshots, all in one read; a snapshot taken before the rows were
    /// written has none. Read them through <see cref="SnapshotSources"/>, never on their own.
    /// </summary>
    Task<IReadOnlyList<NetWorthSnapshotSource>> GetSourcesAsync(Guid userId, IReadOnlyCollection<Guid> snapshotIds, CancellationToken ct = default);

    /// <summary><see cref="GetSourcesAsync"/> for the readers that run with no person in scope (the brokerage history
    /// reader, the FIRE brief job, the split backfill). Opts out of the Owner query filter.</summary>
    Task<IReadOnlyList<NetWorthSnapshotSource>> GetSourcesUnscopedAsync(Guid userId, IReadOnlyCollection<Guid> snapshotIds, CancellationToken ct = default);

    /// <summary>Earliest snapshot for the user — the boundary a history backfill reconstructs up to.</summary>
    Task<NetWorthSnapshot?> GetEarliestByUserIdAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Inserts every given snapshot whose (UserId, SnapshotDate) is not already occupied,
    /// skipping the rest. Never replaces an existing row — real or previously backfilled —
    /// which is what makes a backfill run idempotent and safe to repeat.
    /// </summary>
    Task<int> InsertMissingAsync(IReadOnlyCollection<NetWorthSnapshot> snapshots, CancellationToken ct = default);

    /// <summary>
    /// Writes the cash/invested split onto existing rows, one entry per (user, date), setting only the columns that
    /// are still null - a value already on a row is never replaced, so re-running changes nothing. Rows with no entry
    /// are untouched. Opts out of the Owner query filter (a startup job runs with no person in scope). Returns the
    /// number of rows changed.
    /// </summary>
    Task<int> FillMissingSplitAsync(Guid userId, IReadOnlyCollection<NetWorthSplit> splits, CancellationToken ct = default);
}

/// <summary>The cash/invested split for one snapshot date. Cash + both invested parts equal that day's total.</summary>
public sealed record NetWorthSplit(DateOnly SnapshotDate, decimal CashTotal, decimal BrokerageInvested, decimal CryptoInvested);
