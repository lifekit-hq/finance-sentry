using FinanceSentry.Core.Connections;
using FinanceSentry.Modules.CryptoSync.Domain.Interfaces;

namespace FinanceSentry.Modules.CryptoSync.Domain.Repositories;

public interface IExchangeCredentialRepository
{
    Task AddAsync(ExchangeCredential credential, CancellationToken ct = default);
    Task<ExchangeCredential?> GetAsync(Guid userId, string provider, CancellationToken ct = default);

    /// <summary>The user's credential for the sync, which can run with no person in scope. Opts out of the Owner query filter.</summary>
    Task<ExchangeCredential?> GetUnscopedAsync(Guid userId, string provider, CancellationToken ct = default);

    /// <summary>Every user's active credentials for the venue, for the sync sweep. Opts out of the Owner query filter.</summary>
    Task<IReadOnlyList<ExchangeCredential>> GetAllActiveUnscopedAsync(string provider, CancellationToken ct = default);

    /// <summary>
    /// Stores a credential's connection health alone, straight to the row: the shadow recorder runs after the sync's own
    /// save, whatever state that left the change tracker in. For the no-person sync; opts out of the Owner query filter.
    /// </summary>
    Task SaveHealthUnscopedAsync(Guid credentialId, ConnectionHealth health, CancellationToken ct = default);

    /// <summary>
    /// Runs <paramref name="write"/> only while the venue is still connected, and keeps a disconnect waiting until
    /// it has committed; false, with nothing written, when the venue was disconnected meanwhile. For the sync, which
    /// stores what it read from the venue seconds after it read the credential.
    /// </summary>
    Task<bool> WriteWhileConnectedUnscopedAsync(Guid userId, string provider, Func<Task> write, CancellationToken ct = default);

    void Update(ExchangeCredential credential);
    void Delete(ExchangeCredential credential);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface ICryptoHoldingRepository
{
    /// <summary>Upserts on <c>(UserId, Provider, Asset)</c>.</summary>
    Task UpsertRangeAsync(IReadOnlyList<CryptoHolding> holdings, CancellationToken ct = default);

    /// <summary>Every venue's holdings for the user.</summary>
    Task<IReadOnlyList<CryptoHolding>> GetByUserIdAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Every venue's holdings for the user, for the cross-module reader, which has no person in scope. Opts out of the Owner query filter.</summary>
    Task<IReadOnlyList<CryptoHolding>> GetByUserIdUnscopedAsync(Guid userId, CancellationToken ct = default);

    /// <summary>One venue's open holdings for the user — closed rows (#435 S2) are excluded. For the sync; opts out of the Owner query filter.</summary>
    Task<IReadOnlyList<CryptoHolding>> GetByUserAndProviderUnscopedAsync(
        Guid userId, string provider, CancellationToken ct = default);

    /// <summary>One venue's holdings for the user, closed rows included (disconnect).</summary>
    Task<IReadOnlyList<CryptoHolding>> GetAllByUserAndProviderAsync(
        Guid userId, string provider, CancellationToken ct = default);

    /// <summary>One venue's holdings for the user, closed rows included, for the sync. Opts out of the Owner query filter.</summary>
    Task<IReadOnlyList<CryptoHolding>> GetAllByUserAndProviderUnscopedAsync(
        Guid userId, string provider, CancellationToken ct = default);

    /// <summary>
    /// Soft-closes this venue's open holdings that are not in <paramref name="freshAssets"/>, in one statement, and
    /// returns the assets it closed. A row refreshed after <paramref name="notRefreshedAfter"/> is left open: a
    /// concurrent sync read the venue later and still saw the asset. Opts out of the Owner query filter.
    /// </summary>
    Task<IReadOnlySet<string>> CloseMissingUnscopedAsync(
        Guid userId, string provider, IReadOnlyCollection<string> freshAssets, DateTime notRefreshedAfter, CancellationToken ct = default);

    /// <summary>Marks the given tracked holdings for deletion (used to reconcile sold-out assets).</summary>
    void RemoveRange(IEnumerable<CryptoHolding> holdings);

    /// <summary>Deletes one venue's holdings for the user — never another venue's.</summary>
    Task DeleteByUserAndProviderAsync(Guid userId, string provider, CancellationToken ct = default);

    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface ICryptoTradeRepository
{
    /// <summary>
    /// Persists fills the walk returned, skipping any already recorded for
    /// <c>(UserId, Provider, TradeId)</c> so a re-walk of an already-covered page adds nothing.
    /// </summary>
    Task AddNewAsync(Guid userId, string provider, IReadOnlyList<CryptoTrade> trades, CancellationToken ct = default);
}

public interface ICryptoFlowEventRepository
{
    /// <summary>
    /// Persists the movements a walk returned, skipping any already recorded for
    /// <c>(UserId, Provider, ProviderType, EventId)</c> so a re-walked window adds nothing. For the sync; opts out of
    /// the Owner query filter.
    /// </summary>
    Task AddNewUnscopedAsync(
        Guid userId, string provider, IReadOnlyList<CryptoFlow> flows, DateTime recordedAt, CancellationToken ct = default);
}
