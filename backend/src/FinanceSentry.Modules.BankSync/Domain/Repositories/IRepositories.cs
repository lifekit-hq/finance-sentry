namespace FinanceSentry.Modules.BankSync.Domain.Repositories;

using FinanceSentry.Core.Connections;
using FinanceSentry.Modules.BankSync.Domain;

/// <summary>
/// Repository interface for BankAccount aggregate root operations.
/// </summary>
public interface IBankAccountRepository
{
    /// <summary>
    /// Add a new bank account.
    /// </summary>
    Task<BankAccount> AddAsync(BankAccount account, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get bank account by ID. Runs under the Owner query filter: a request only finds its own accounts.
    /// </summary>
    Task<BankAccount?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get bank account by ID for the no-person callers (scheduled sync, sync-completion handler).
    /// Opts out of the Owner query filter.
    /// </summary>
    Task<BankAccount?> GetByIdUnscopedAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get bank account by its provider-side external account ID, of any person: the bank-link finalize must see
    /// a row another person holds for the same provider account. Opts out of the Owner query filter.
    /// </summary>
    Task<BankAccount?> GetByExternalAccountIdUnscopedAsync(string externalAccountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether any row — active or soft-deleted, of any user — already holds this provider-side
    /// external account ID (the unique index covers both). Opts out of the Owner query filter.
    /// </summary>
    Task<bool> ExistsByExternalAccountIdUnscopedAsync(string externalAccountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get all accounts for a user. Runs under the Owner query filter.
    /// </summary>
    Task<IEnumerable<BankAccount>> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get all accounts for a user for the no-person callers (cross-module readers, background jobs).
    /// Opts out of the Owner query filter and keeps the explicit user predicate.
    /// </summary>
    Task<IEnumerable<BankAccount>> GetByUserIdUnscopedAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The health of every active account of <paramref name="userId"/>, projected to the columns the read surfaces need
    /// (<see cref="IConnectionHealthReader"/>), not the full rows. Opts out of the Owner query filter and keeps the
    /// explicit user predicate.
    /// </summary>
    Task<IReadOnlyList<StoredAccountHealthRow>> GetHealthByUserUnscopedAsync(
        Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Update existing bank account.
    /// </summary>
    Task<BankAccount> UpdateAsync(BankAccount account, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores an account's connection health alone, straight to the row: the shadow recorder runs after the sync's own
    /// save, whatever state that left the change tracker in. For the no-person sync; opts out of the Owner query filter.
    /// </summary>
    Task SaveHealthUnscopedAsync(Guid accountId, ConnectionHealth health, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores the account's provider identifiers (IBAN, card numbers, card expiry, last four) alone, straight to the
    /// row, so a discovery pass cannot write its stale snapshot of health, sync status or balances back. For the
    /// no-person discovery; opts out of the Owner query filter.
    /// </summary>
    Task SaveProviderIdentifiersUnscopedAsync(BankAccount account, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores the account's lifecycle marks (<see cref="BankAccount.ClosedAt"/>, reason, closer, predecessor and
    /// <see cref="BankAccount.AbsentSince"/>) alone, straight to the row, for the same reason as
    /// <see cref="SaveProviderIdentifiersUnscopedAsync"/>. For the no-person discovery and the reopen of a row the
    /// request already found under the Owner query filter; opts out of that filter.
    /// </summary>
    Task SaveLifecycleUnscopedAsync(BankAccount account, CancellationToken cancellationToken = default);

    /// <summary>
    /// Delete bank account (soft delete by setting IsActive = false).
    /// </summary>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Hard-remove the bank account row from the DB (used by the institution
    /// disconnect flow so the parent credential/connection can be removed
    /// without a dangling FK).
    /// </summary>
    Task<bool> HardDeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically claims the account for a sync: one conditional UPDATE moves <c>SyncStatus</c> to
    /// "syncing" unless it already is, so of any number of concurrent callers exactly one gets true.
    /// False when another sync holds the account (or it is missing or inactive). Opts out of the Owner
    /// query filter; the claim is released by the sync's own completion or by <c>StaleSyncReaperJob</c>.
    /// </summary>
    Task<bool> TryClaimSyncUnscopedAsync(Guid accountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Releases a claim: one conditional UPDATE moves <c>SyncStatus</c> from "syncing" to "active" and clears the
    /// last error. It bypasses the change tracker, so a context left holding pending changes by a failed save
    /// cannot block it. Opts out of the Owner query filter.
    /// </summary>
    Task ReleaseSyncUnscopedAsync(Guid accountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Releases, in one conditional UPDATE, every account still claimed by a sync that last touched it before
    /// <paramref name="claimedBefore"/>: back to "active" with no error, its connection health as it was. A sync that
    /// finishes, or claims, meanwhile keeps what it wrote. Returns how many. Opts out of the Owner query filter.
    /// </summary>
    Task<int> ReleaseSyncClaimsUnscopedAsync(DateTime claimedBefore, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get every user's active (IsActive=true) accounts regardless of sync status, except retired ones
    /// (<see cref="BankAccount.ClosedAt"/> set: nothing syncs them) and fake
    /// <see cref="BankAccount.SeededProvider"/> accounts, so a seeded user is invisible to the scheduler, the
    /// cross-user jobs and the cross-module readers. Opts out of the Owner query filter.
    /// </summary>
    Task<IEnumerable<BankAccount>> GetAllActiveUnscopedAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Save changes to database.
    /// </summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Repository interface for Transaction operations.
/// </summary>
public interface ITransactionRepository
{
    /// <summary>
    /// Writes the category only while the row still holds <paramref name="from"/>; false when it moved meanwhile.
    /// </summary>
    Task<bool> TryMoveCategoryAsync(Guid transactionId, string? from, string to, CancellationToken cancellationToken = default);

    /// <summary>Re-reads a transaction this context already holds, so a later read sees what another writer stored.</summary>
    Task ReloadAsync(Transaction transaction, CancellationToken cancellationToken = default);

    /// <summary>
    /// Add a new transaction.
    /// </summary>
    Task<Transaction> AddAsync(Transaction transaction, CancellationToken cancellationToken = default);

    /// <summary>
    /// Add multiple transactions in batch.
    /// </summary>
    Task<IEnumerable<Transaction>> AddRangeAsync(IEnumerable<Transaction> transactions, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get transaction by ID.
    /// </summary>
    Task<Transaction?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get all transactions for an account for the scheduled sync. Opts out of the Owner query filter.
    /// </summary>
    Task<IEnumerable<Transaction>> GetByAccountIdUnscopedAsync(Guid accountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The account's pending rows the pending reconciler retired (soft-deleted while still pending, with no
    /// archive reason — an account removal or retention purge stamps one). Tracked, so a settled copy of the
    /// same hash can reactivate the row (#1229). Opts out of the Owner and soft-delete query filters, as the
    /// scheduled sync has no person in scope.
    /// </summary>
    Task<IReadOnlyList<Transaction>> GetRetiredPendingByAccountIdUnscopedAsync(Guid accountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get transactions by account ID with pagination.
    /// </summary>
    Task<IEnumerable<Transaction>> GetByAccountIdAsync(Guid accountId, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get transactions posted after a specific date.
    /// </summary>
    Task<IEnumerable<Transaction>> GetByAccountIdAndDateAsync(Guid accountId, DateTime desde, CancellationToken cancellationToken = default);

    /// <summary>
    /// Check if transaction with unique hash already exists for account.
    /// </summary>
    Task<bool> ExistsByUniqueHashAsync(Guid accountId, string uniqueHash, CancellationToken cancellationToken = default);

    /// <summary>
    /// All UniqueHash values for the account, <b>including soft-deleted (IsActive=false) rows</b>.
    /// Bypasses the global IsActive query filter so dedup catches hashes that still occupy the
    /// unique index (AccountId, UniqueHash); otherwise re-syncing a previously soft-deleted
    /// transaction violates the constraint and poisons the whole batch. Also opts out of the Owner
    /// query filter, as the scheduled sync has no person in scope.
    /// </summary>
    Task<IReadOnlyCollection<string>> GetAllUniqueHashesByAccountIdUnscopedAsync(Guid accountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get transaction count for an account.
    /// </summary>
    Task<int> CountByAccountIdAsync(Guid accountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get all transactions for a user across all accounts. Runs under the Owner query filter.
    /// </summary>
    Task<IEnumerable<Transaction>> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get all transactions for a user across all accounts for the no-person callers (cross-module
    /// readers, background jobs). Opts out of the Owner query filter and keeps the explicit user predicate.
    /// </summary>
    Task<IEnumerable<Transaction>> GetByUserIdUnscopedAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get all transactions for a user posted or occurring on/after the given date. Runs under the
    /// Owner query filter.
    /// </summary>
    Task<IEnumerable<Transaction>> GetByUserIdSinceAsync(Guid userId, DateTime since, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get all transactions for a user posted or occurring on/after the given date for the no-person
    /// callers (cross-module readers, background jobs). Opts out of the Owner query filter and keeps the
    /// explicit user predicate.
    /// </summary>
    Task<IEnumerable<Transaction>> GetByUserIdSinceUnscopedAsync(Guid userId, DateTime since, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get a user's transactions whose effective date (<c>PostedDate ?? TransactionDate</c>) falls in
    /// [<paramref name="fromUtc"/>, <paramref name="toUtc"/>] for the no-person callers (cross-module
    /// readers, background jobs). The window is applied in SQL. Opts out of the Owner query filter and
    /// keeps the explicit user predicate.
    /// </summary>
    Task<IEnumerable<Transaction>> GetByUserIdInRangeUnscopedAsync(Guid userId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Composed, server-side filtered read for the global ledger: applies every dimension of
    /// <paramref name="filter"/> in SQL (account, category, date range, amount, search, type),
    /// orders by <c>PostedDate ?? TransactionDate</c> descending, and pages the result. The
    /// returned count reflects the filtered set, not the user's whole transaction table.
    /// </summary>
    Task<(IReadOnlyList<Transaction> Items, int TotalCount)> GetFilteredByUserIdAsync(
        Guid userId, TransactionFilter filter, int offset, int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Composed, server-side filtered read scoped to one account (per-account transaction page).
    /// Same filter dimensions as <see cref="GetFilteredByUserIdAsync"/> minus account selection,
    /// which is fixed by <paramref name="accountId"/>.
    /// </summary>
    Task<(IReadOnlyList<Transaction> Items, int TotalCount)> GetFilteredByAccountIdAsync(
        Guid accountId, TransactionFilter filter, int offset, int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Soft-deletes all transactions for an account (sets IsActive=false) for account removal flow.
    /// Uses IgnoreQueryFilters() internally to find already-inactive rows (idempotent).
    /// </summary>
    Task SoftDeleteByAccountIdAsync(Guid accountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Save changes to database.
    /// </summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Repository interface for SyncJob operations.
/// </summary>
public interface ISyncJobRepository
{
    /// <summary>
    /// Add a new sync job.
    /// </summary>
    Task<SyncJob> AddAsync(SyncJob job, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get sync job by ID. Runs under the Owner query filter.
    /// </summary>
    Task<SyncJob?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get all sync jobs for an account.
    /// </summary>
    Task<IEnumerable<SyncJob>> GetByAccountIdAsync(Guid accountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get the most recent sync job for an account.
    /// </summary>
    Task<SyncJob?> GetLatestByAccountIdAsync(Guid accountId, CancellationToken cancellationToken = default);

    /// <summary>How many syncs of the account started at or after <paramref name="since"/> and read the bank successfully.</summary>
    Task<int> CountSucceededSinceAsync(Guid accountId, DateTime since, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks failed, in one conditional UPDATE, every job still "running" that started before
    /// <paramref name="startedBefore"/>. A job that completes meanwhile keeps its own outcome. Returns how many. Opts
    /// out of the Owner query filter.
    /// </summary>
    Task<int> FailRunningUnscopedAsync(
        DateTime startedBefore, string errorMessage, string errorCode, CancellationToken cancellationToken = default);

    /// <summary>
    /// Update sync job.
    /// </summary>
    Task<SyncJob> UpdateAsync(SyncJob job, CancellationToken cancellationToken = default);

    /// <summary>
    /// Delete sync job (hard delete, safe for job records).
    /// </summary>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Get the most recent successful sync job for any account owned by the user.
    /// Returns null if no successful sync has ever completed for the user.
    /// </summary>
    Task<SyncJob?> GetLatestSuccessfulByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The completion time of the most recent <b>successful</b> sync per account for the user
    /// (accountId → CompletedAt). Accounts that have never synced successfully are absent.
    /// Distinct from an account's last sync <i>attempt</i> — used to surface how stale the data
    /// really is when recent attempts have been failing.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, DateTime>> GetLastSuccessfulSyncTimesByUserAsync(
        Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// <see cref="GetLastSuccessfulSyncTimesByUserAsync"/> for the no-person callers (cross-module
    /// readers). Opts out of the Owner query filter and keeps the explicit user predicate.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, DateTime>> GetLastSuccessfulSyncTimesByUserUnscopedAsync(
        Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Save changes to database.
    /// </summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IMonobankCredentialRepository : IConnectionHealthStore
{
    Task<MonobankCredential> AddAsync(MonobankCredential credential, CancellationToken cancellationToken = default);
    Task<MonobankCredential?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Credential by ID for the scheduled sync, which has no person in scope. Opts out of the Owner query filter.
    /// </summary>
    Task<MonobankCredential?> GetByIdUnscopedAsync(Guid id, CancellationToken cancellationToken = default);
    Task<MonobankCredential?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// All stored Monobank credentials of every user. Used by the account-discovery pass, which re-lists
    /// provider accounts for every connected Monobank token. Opts out of the Owner query filter.
    /// </summary>
    Task<IReadOnlyList<MonobankCredential>> GetAllUnscopedAsync(CancellationToken cancellationToken = default);
    Task<MonobankCredential> UpdateAsync(MonobankCredential credential, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Repository for counterparty definitions and their match rules.
/// </summary>
public interface ICounterpartyRepository
{
    /// <summary>
    /// Returns counterparties that apply to <paramref name="userId"/>: those owned by the
    /// user plus system defaults (UserId == Guid.Empty), with Rules eagerly loaded.
    /// </summary>
    Task<IReadOnlyList<Counterparty>> GetForUserAsync(
        Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Returns the counterparty by id, or null when it does not exist.</summary>
    Task<Counterparty?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Persists changes made to a previously-fetched counterparty.</summary>
    Task<Counterparty> UpdateAsync(Counterparty counterparty, CancellationToken cancellationToken = default);
}

public interface ITrueLayerConnectionRepository : IConnectionHealthStore
{
    Task<TrueLayerConnection> AddAsync(TrueLayerConnection connection, CancellationToken cancellationToken = default);
    Task<TrueLayerConnection?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Connection by ID for the token refresh and the scheduled sync, which have no person in scope.
    /// Opts out of the Owner query filter.
    /// </summary>
    Task<TrueLayerConnection?> GetByIdUnscopedAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The person's own connection by its connect-flow reference, for the signed-in finalize call.</summary>
    Task<TrueLayerConnection?> GetByUserAndReferenceAsync(Guid userId, string reference, CancellationToken cancellationToken = default);
    Task<TrueLayerConnection?> GetByUserAndProviderAsync(Guid userId, string providerId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TrueLayerConnection>> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// All LINKED connections of every user. Used by the account-discovery pass to re-list provider accounts
    /// for every connection that has a usable refresh token. Opts out of the Owner query filter.
    /// </summary>
    Task<IReadOnlyList<TrueLayerConnection>> GetAllLinkedUnscopedAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// LINKED connections whose consent expires on/before <paramref name="threshold"/> (and hasn't
    /// already lapsed), of every user — the pre-expiry reminder detector uses this to nudge the user to
    /// reconnect. Opts out of the Owner query filter.
    /// </summary>
    Task<IReadOnlyList<TrueLayerConnection>> GetLinkedExpiringBeforeUnscopedAsync(DateTime threshold, CancellationToken cancellationToken = default);
    Task<TrueLayerConnection> UpdateAsync(TrueLayerConnection connection, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

/// <summary>Enable Banking consents. The methods named Unscoped opt out of the Owner query filter: the sync has no person in scope.</summary>
public interface IEnableBankingConnectionRepository : IConnectionHealthStore
{
    Task<EnableBankingConnection> AddAsync(EnableBankingConnection connection, CancellationToken cancellationToken = default);
    Task<EnableBankingConnection?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<EnableBankingConnection?> GetByIdUnscopedAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>The person's own consent by its connect-flow reference, for the signed-in finalize call.</summary>
    Task<EnableBankingConnection?> GetByUserAndReferenceAsync(Guid userId, string reference, CancellationToken cancellationToken = default);
    Task<EnableBankingConnection?> GetByUserAndProviderAsync(Guid userId, string providerId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EnableBankingConnection>> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EnableBankingConnection>> GetAllLinkedUnscopedAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EnableBankingConnection>> GetLinkedExpiringBeforeUnscopedAsync(DateTime threshold, CancellationToken cancellationToken = default);
    Task<EnableBankingConnection> UpdateAsync(EnableBankingConnection connection, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

/// <summary>
/// The connection-level health of one provider's connection rows (<see cref="MonobankCredential"/>,
/// <see cref="TrueLayerConnection"/>): the record the connection-health policy keeps per token or consent.
/// Every method opts out of the Owner query filter: the sync and discovery that call it have no person in scope.
/// </summary>
public interface IConnectionHealthStore
{
    /// <summary>The row's health read straight from the database, untracked, so a sibling sync's write is seen.</summary>
    Task<StoredConnectionHealth?> GetHealthUnscopedAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Stores the row's health alone, straight to the row, and keeps a tracked copy of the row in step.</summary>
    Task SaveHealthUnscopedAsync(Guid id, ConnectionHealth health, CancellationToken cancellationToken = default);

    /// <summary>
    /// How this provider's other connections, of every user, stand since <paramref name="since"/>: how many are
    /// failing (not Healthy, last failure in the window) and whether any of them succeeded in the window.
    /// </summary>
    Task<ProviderHealthSnapshot> GetProviderHealthUnscopedAsync(
        Guid excludingId, DateTimeOffset since, CancellationToken cancellationToken = default);

    /// <summary>
    /// The health of every one of <paramref name="userId"/>'s rows, for the read surfaces
    /// (<see cref="IConnectionHealthReader"/>). Opts out of the Owner query filter and keeps
    /// the explicit user predicate.
    /// </summary>
    Task<IReadOnlyList<StoredConnectionHealthRow>> GetHealthByUserUnscopedAsync(
        Guid userId, CancellationToken cancellationToken = default);
}

/// <summary>A connection row's health, with its consent expiry where the provider has one.</summary>
public sealed record StoredConnectionHealth(ConnectionHealth Health, DateTime? ExpiresAt);

/// <summary>One connection row's id and health; see <see cref="IConnectionHealthStore.GetHealthByUserUnscopedAsync"/>.</summary>
public sealed record StoredConnectionHealthRow(Guid Id, ConnectionHealth Health);

/// <summary>One account's id, provider, own health and the connection it belongs to; see <see cref="IBankAccountRepository.GetHealthByUserUnscopedAsync"/>.</summary>
public sealed record StoredAccountHealthRow(Guid Id, string Provider, ConnectionHealth Health, Guid? ConnectionId, bool Retired = false);

/// <summary>How a provider's other connections stand in a recent window; see <see cref="IConnectionHealthStore"/>.</summary>
public sealed record ProviderHealthSnapshot(int OtherConnectionsFailing, bool AnyOtherConnectionSucceeded);
