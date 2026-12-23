namespace FinanceSentry.Modules.BankSync.Application.Services;

using FinanceSentry.Core.Connections;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Exceptions;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Infrastructure.Encryption;
using FinanceSentry.Infrastructure.Logging;
using FinanceSentry.Infrastructure.Observability.Hangfire;
using FinanceSentry.Modules.BankSync.Application.Connections;
using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Modules.BankSync.Domain.Events;
using FinanceSentry.Modules.BankSync.Domain.Interfaces;
using FinanceSentry.Modules.BankSync.Domain.Repositories;
using FinanceSentry.Modules.BankSync.Infrastructure.Monobank;
using FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;
using FinanceSentry.Modules.BankSync.Infrastructure.TrueLayer;

/// <summary>
/// Result returned by a sync operation.
/// </summary>
public record SyncResult(
    bool Success,
    int TransactionCountFetched,
    int TransactionCountDeduped,
    string? ErrorCode,
    string? ErrorMessage);

/// <summary>
/// Drives the full transaction sync lifecycle for a single account:
/// create job → decrypt token → fetch from provider → deduplicate → persist → update account state.
/// Supports Monobank and TrueLayer (both timestamp-based) providers.
/// </summary>
public interface IScheduledSyncService
{
    Task<SyncResult> PerformFullSyncAsync(
        Guid accountId,
        CancellationToken ct = default,
        string? preAcquiredTrueLayerAccessToken = null);
}

/// <inheritdoc />
public class ScheduledSyncService(
    IBankAccountRepository accounts,
    ITransactionRepository transactions,
    ISyncJobRepository syncJobs,
    ICredentialEncryptionService encryption,
    ITransactionDeduplicationService dedup,
    IBankSyncLogger logger,
    IBankProviderFactory providerFactory,
    IMonobankCredentialRepository monobankCredentials,
    ITrueLayerConnectionRepository truelayerConnections,
    IEnableBankingConnectionRepository enableBankingConnections,
    ITrueLayerClient truelayerClient,
    MonobankBalanceCache monobankBalanceCache,
    IAlertGeneratorService alerts,
    IUserAlertPreferencesReader userPreferences,
    IEventBus eventBus,
    ITrueLayerTokenRefreshService trueLayerTokenRefresh,
    IBankConnectionHealth connectionHealth) : IScheduledSyncService
{
    private readonly IBankAccountRepository _accounts = accounts;
    private readonly ITransactionRepository _transactions = transactions;
    private readonly ISyncJobRepository _syncJobs = syncJobs;
    private readonly ICredentialEncryptionService _encryption = encryption;
    private readonly ITransactionDeduplicationService _dedup = dedup;
    private readonly IBankSyncLogger _logger = logger;
    private readonly IBankProviderFactory _providerFactory = providerFactory;
    private readonly IMonobankCredentialRepository _monobankCredentials = monobankCredentials;
    private readonly ITrueLayerConnectionRepository _truelayerConnections = truelayerConnections;
    private readonly IEnableBankingConnectionRepository _enableBankingConnections = enableBankingConnections;
    private readonly ITrueLayerClient _truelayerClient = truelayerClient;
    private readonly MonobankBalanceCache _monobankBalanceCache = monobankBalanceCache;
    private readonly IAlertGeneratorService _alerts = alerts;
    private readonly IUserAlertPreferencesReader _userPreferences = userPreferences;
    private readonly IEventBus _eventBus = eventBus;
    private readonly ITrueLayerTokenRefreshService _trueLayerTokenRefresh = trueLayerTokenRefresh;
    private readonly IBankConnectionHealth _connectionHealth = connectionHealth;

    /// <inheritdoc />
    public async Task<SyncResult> PerformFullSyncAsync(
          Guid accountId,
          CancellationToken ct = default,
          string? preAcquiredTrueLayerAccessToken = null)
    {
        var startedAt = DateTime.UtcNow;

        // The atomic claim is the only lock: of any concurrent starts for this account exactly one wins.
        // It runs before the account is loaded, so the entity read below already carries "syncing".
        if (!await _accounts.TryClaimSyncUnscopedAsync(accountId, ct))
        {
            return await _accounts.GetByIdUnscopedAsync(accountId, ct) is null
                ? new SyncResult(false, 0, 0, "ACCOUNT_NOT_FOUND", "Account not found.")
                : new SyncResult(false, 0, 0, "SYNC_IN_PROGRESS", "A sync is already in progress for this account.");
        }

        Domain.BankAccount account;
        SyncJob job;
        try
        {
            account = await _accounts.GetByIdUnscopedAsync(accountId, ct)
                ?? throw new InvalidOperationException($"Account {accountId} vanished after its sync was claimed.");

            // The bank's daily limit on unattended reads is checked before a job row exists: a refused run leaves
            // no row to count against the next one, and it is a skip, not a provider failure.
            if (account.Provider == EnableBankingAdapter.Name
                && await _syncJobs.CountSucceededSinceAsync(accountId, startedAt.AddHours(-24), ct) >= EnableBankingMaxSyncsPerDay)
            {
                await ReleaseClaimAsync(accountId, CancellationToken.None);
                return new SyncResult(false, 0, 0, RateLimitedCode, "The bank allows about four reads a day; the account is read again later.");
            }

            job = new SyncJob(accountId, account.UserId)
            {
                Status = "running",
                StartedAt = startedAt
            };
            await _syncJobs.AddAsync(job, ct);
        }
        catch
        {
            await ReleaseClaimAsync(accountId, CancellationToken.None);
            throw;
        }

        _logger.SyncStarted(job.CorrelationId ?? job.Id.ToString(), accountId);

        try
        {
            SyncResult result;

            if (account.Provider == "monobank")
                result = await SyncMonobankAsync(account, job, startedAt, ct);
            else if (account.Provider == "truelayer")
                result = await SyncTrueLayerAsync(account, job, startedAt, ct, preAcquiredTrueLayerAccessToken);
            else if (account.Provider == EnableBankingAdapter.Name)
                result = await SyncEnableBankingAsync(account, job, startedAt, ct);
            else
                throw new InvalidOperationException(
                    $"Unknown provider '{account.Provider}' for account {account.Id}.");

            await EvaluateAlertsAfterSuccessAsync(account, ct);
            await _connectionHealth.RecordSyncSuccessAsync(account, ct);
            await PublishSyncCompletedAsync(account, result, ct);

            return result;
        }
        catch (Exception ex)
        {
            // Every failure is recorded with the connection-health policy (Option B). For a provider in
            // ConnectionHealth:ActiveProviders the policy also raises the alert it earns and decides reauth_required;
            // for one still in shadow mode the sync's own classification decides both, as before, except that a
            // failure the policy has not confirmed is retried next cycle like a transient failure: one failed request
            // neither alerts nor marks the account failed or parked, and the later attempt that fails too does.
            // A cancellation of ours says nothing about the provider.
            var cancelledByCaller = ex is OperationCanceledException && ct.IsCancellationRequested;
            var verdict = await _connectionHealth.RecordSyncFailureAsync(account, ex, cancelledByCaller, CancellationToken.None);
            var policyDriven = _connectionHealth.IsActive(account.Provider);
            var consentEnd = await ReadConsentEndForRefusalAsync(account, ex, accountId, job);
            var (legacyCode, legacyKind) = Classify(ex, account.Provider, consentEnd);
            if (!policyDriven && verdict.Unconfirmed)
                legacyKind = FailureKind.Transient;
            var errorCode = policyDriven ? verdict.Failure.Code : legacyCode;

            var correlationId = job.CorrelationId ?? job.Id.ToString();

            // Bookkeeping that frees the claim runs on CancellationToken.None: a cancelled caller token
            // must not leave the account "syncing" with a "running" job.
            try
            {
                job.MarkFailed(ex.Message, errorCode);
                await _syncJobs.UpdateAsync(job, CancellationToken.None);
            }
            catch (Exception jobEx)
            {
                _logger.SyncFailed(correlationId, accountId, JobUpdateFailedCode, jobEx.Message, job.RetryCount);
            }

            try
            {
                var freshAccount = await _accounts.GetByIdUnscopedAsync(accountId, CancellationToken.None);
                if (freshAccount != null)
                {
                    // reauth_required parks the account until the user reconnects, so under the policy it waits for the
                    // credential loss to be confirmed; a suspect failure leaves it syncing to be confirmed or cleared.
                    var reauth = policyDriven ? verdict.CredentialLost : legacyKind == FailureKind.Reauth;
                    var transient = policyDriven
                        ? verdict.Failure.Class.IsTransientLike() || cancelledByCaller
                        : legacyKind == FailureKind.Transient;

                    if (reauth)
                        freshAccount.MarkReauthRequired();
                    else if (transient && freshAccount.SyncStatus == "syncing")
                        freshAccount.MarkTransientRetry();
                    else if (freshAccount.SyncStatus == "syncing")
                        freshAccount.MarkFailed(DescribeFailure(errorCode, ex));

                    await _accounts.UpdateAsync(freshAccount, CancellationToken.None);
                }
            }
            catch (Exception releaseEx)
            {
                _logger.SyncFailed(correlationId, accountId, ClaimReleaseFailedCode, releaseEx.Message, job.RetryCount);
                await ReleaseClaimAsync(accountId, CancellationToken.None);
            }

            _logger.SyncFailed(correlationId, accountId, errorCode ?? "UNKNOWN", ex.Message, job.RetryCount);

            // Shadow mode: throttling, provider 5xx, network and timeout failures are self-healing — the next
            // scheduled cycle retries, as it does an unconfirmed failure — so only a genuine, confirmed failure
            // alerts, on the account.
            if (!policyDriven && legacyKind != FailureKind.Transient)
            {
                await EvaluateSyncFailureAlertAsync(
                    account, errorCode,
                    legacyKind is FailureKind.Reauth or FailureKind.CredentialSuspect
                        ? SyncFailureClass.Credential
                        : SyncFailureClass.Unknown,
                    ct);
            }

            return new SyncResult(false, 0, 0, errorCode, ex.Message);
        }
    }

    /// <summary>
    /// Frees the claim with a single conditional UPDATE that does not depend on the change tracker, so it holds
    /// when a failed save has left the context unusable. Used where there is no job to fail yet and as the
    /// fallback when the failure bookkeeping itself throws; only a startup sweep would otherwise release it.
    /// A failed release is logged.
    /// </summary>
    private async Task ReleaseClaimAsync(Guid accountId, CancellationToken ct)
    {
        try
        {
            await _accounts.ReleaseSyncUnscopedAsync(accountId, ct);
        }
        catch (Exception releaseEx)
        {
            _logger.SyncFailed(accountId.ToString(), accountId, ClaimReleaseFailedCode, releaseEx.Message, 0);
        }
    }

    /// <summary>
    /// Publishes <see cref="AccountSyncCompletedEvent"/> after a successful sync. This is
    /// what drives the intraday net-worth snapshot refresh (FirstSyncSnapshotTrigger) —
    /// the event was defined and handled but never published, so the trigger was dead
    /// code and the day's snapshot stayed frozen at the 01:00 UTC backstop run.
    /// Best-effort: a downstream reaction must not fail the sync.
    /// </summary>
    private async Task PublishSyncCompletedAsync(Domain.BankAccount account, SyncResult result, CancellationToken ct)
    {
        try
        {
            await _eventBus.Publish(new AccountSyncCompletedEvent(
                account.Id, account.UserId, account.Provider, "success",
                result.TransactionCountFetched, account.CurrentBalance, null, null), ct);
        }
        catch
        {
            // best-effort
        }
    }

    private async Task EvaluateAlertsAfterSuccessAsync(Domain.BankAccount account, CancellationToken ct)
    {
        try
        {
            var prefs = await _userPreferences.GetAsync(account.UserId, ct);
            if (prefs is null) return;

            if (prefs.LowBalanceAlerts && account.CurrentBalance.HasValue)
            {
                var balance = account.CurrentBalance.Value;
                if (balance < prefs.LowBalanceThreshold)
                {
                    await _alerts.GenerateLowBalanceAlertAsync(
                        account.UserId, account.Id, account.BankName,
                        balance, prefs.LowBalanceThreshold, ct);
                }
                else
                {
                    await _alerts.ResolveLowBalanceAlertAsync(account.UserId, account.Id, ct);
                }
            }
        }
        catch
        {
            // best-effort: alert generation failure must not break sync
        }
    }

    /// <summary>Shadow mode: the sync's own sync-failure alert, keyed on the account, exactly as before the policy.</summary>
    private async Task EvaluateSyncFailureAlertAsync(
        Domain.BankAccount account, string? errorCode, SyncFailureClass failureClass, CancellationToken ct)
    {
        try
        {
            var prefs = await _userPreferences.GetAsync(account.UserId, ct);
            if (prefs is null || !prefs.SyncFailureAlerts) return;

            await _alerts.GenerateSyncFailureAlertAsync(
                account.UserId, account.Provider, account.Id, account.BankName, errorCode, failureClass, ct);
        }
        catch
        {
            // best-effort
        }
    }

    private async Task<SyncResult> SyncMonobankAsync(
        Domain.BankAccount account, SyncJob job, DateTime startedAt, CancellationToken ct)
    {
        if (account.MonobankCredentialId is null)
            throw new InvalidOperationException($"Monobank account {account.Id} has no credential id.");

        var cred = await _monobankCredentials.GetByIdUnscopedAsync(account.MonobankCredentialId.Value, ct)
            ?? throw new InvalidOperationException($"Monobank credential {account.MonobankCredentialId} not found.");

        var plainToken = CredentialUnreadableException.Decrypt(
            _encryption, cred.EncryptedToken, cred.Iv, cred.AuthTag, cred.KeyVersion);
        _logger.CredentialAccessed(job.CorrelationId ?? job.Id.ToString(), account.Id);

        var provider = _providerFactory.Resolve("monobank");

        // Per-account watermark, NOT cred.LastSyncAt: the credential is shared by every card
        // on the token, so a shared timestamp lets the first-synced card starve the others'
        // fetch windows (cards added later never received their initial history import).
        var since = account.LastTransactionSyncAt;
        var (candidates, _) = await provider.SyncTransactionsAsync(
            plainToken, account.ExternalAccountId, account.Id, account.UserId, since, ct);

        var entities = await PersistAndReconcileAsync(account.Id, candidates, ct);

        account.LastTransactionSyncAt = DateTime.UtcNow;

        // T031: update last sync timestamp on credential (kept for display/reaper purposes)
        cred.LastSyncAt = DateTime.UtcNow;
        await _monobankCredentials.UpdateAsync(cred, ct);

        // Refresh live balance from Monobank /personal/client-info. The endpoint
        // is rate-limited to one call per 60s per token, so we check the shared
        // MonobankBalanceCache first (primed by whichever sibling account synced
        // first this cycle) and only call the API when the cache is cold. On
        // rate-limit / transient failure we keep the prior balance rather than
        // zeroing it.
        var freshSelf = _monobankBalanceCache.TryGet(plainToken, account.ExternalAccountId);
        if (freshSelf is null)
        {
            try
            {
                var freshAccounts = await provider.GetAccountsAsync(plainToken, ct);
                foreach (var fa in freshAccounts)
                    _monobankBalanceCache.Set(plainToken, fa.ExternalAccountId, fa);
                freshSelf = freshAccounts.FirstOrDefault(a => a.ExternalAccountId == account.ExternalAccountId);
            }
            catch (Infrastructure.Monobank.MonobankException)
            {
                // Rate limit or transient — leave the prior balance in place.
            }
        }

        if (freshSelf is not null)
        {
            // Backfill / refresh the card product type (black/white/…) from client-info so
            // pre-existing accounts (connected before ProductType was captured) get grouped,
            // and heal the account type + credit limit so a card that gained (or always had)
            // a credit line flips to the liability convention instead of counting its limit
            // as own money.
            if (freshSelf.ProductType is { Length: > 0 } productType && account.ProductType != productType)
                account.ProductType = productType;
            if (!string.IsNullOrEmpty(freshSelf.AccountType) && account.AccountType != freshSelf.AccountType)
                account.AccountType = freshSelf.AccountType;
            account.CreditLimit = freshSelf.CreditLimit;
        }

        account.MarkActive(freshSelf?.CurrentBalance ?? account.CurrentBalance ?? 0m);
        await _accounts.UpdateAsync(account, ct);

        var lastTxDate = entities.Count > 0
            ? entities.Max(t => t.PostedDate ?? t.TransactionDate)
            : (DateTime?)null;

        job.MarkSuccess(candidates.Count, entities.Count, lastTxDate);
        await _syncJobs.UpdateAsync(job, ct);

        var durationMs = (long)(DateTime.UtcNow - startedAt).TotalMilliseconds;
        _logger.SyncCompleted(job.CorrelationId ?? job.Id.ToString(), account.Id,
            candidates.Count, entities.Count, durationMs);

        return new SyncResult(true, candidates.Count, entities.Count, null, null);
    }

    /// <summary>Syncs per account and day the bank lets an unattended reader make; the sync that would be the next is refused.</summary>
    public const int EnableBankingMaxSyncsPerDay = 4;

    public const string RateLimitedCode = "SYNC_RATE_LIMITED";

    private async Task<SyncResult> SyncEnableBankingAsync(
        Domain.BankAccount account, SyncJob job, DateTime startedAt, CancellationToken ct)
    {
        if (account.EnableBankingConnectionId is null)
            throw new InvalidOperationException($"Enable Banking account {account.Id} has no connection id.");
        var connectionId = account.EnableBankingConnectionId.Value;

        var connection = await _enableBankingConnections.GetByIdUnscopedAsync(connectionId, ct)
            ?? throw new InvalidOperationException($"Enable Banking connection {connectionId} not found.");
        var sessionId = CredentialUnreadableException.Decrypt(
            _encryption, connection.EncryptedSessionId, connection.Iv, connection.AuthTag, connection.KeyVersion);

        var provider = (EnableBankingAdapter)_providerFactory.Resolve(EnableBankingAdapter.Name);
        var (candidates, _) = await provider.SyncTransactionsAsync(
            sessionId, account.ExternalAccountId, account.Id, account.UserId, account.LastTransactionSyncAt, ct);
        var entities = await PersistAndReconcileAsync(account.Id, candidates, ct);

        account.LastTransactionSyncAt = DateTime.UtcNow;
        connection.LastSyncAt = DateTime.UtcNow;
        await _enableBankingConnections.UpdateAsync(connection, ct);

        // A balance that cannot be read keeps the prior one: zeroing it would record a phantom drop in net worth.
        decimal? latestBalance = null;
        try
        {
            latestBalance = await provider.GetBalanceAsync(
                sessionId, account.ExternalAccountId, account.AccountType == "credit", ct);
        }
        catch (EnableBankingException)
        {
        }

        account.MarkActive(latestBalance ?? account.CurrentBalance ?? 0m);
        await _accounts.UpdateAsync(account, ct);

        var lastTxDate = entities.Count > 0 ? entities.Max(t => t.PostedDate ?? t.TransactionDate) : (DateTime?)null;
        job.MarkSuccess(candidates.Count, entities.Count, lastTxDate);
        await _syncJobs.UpdateAsync(job, ct);

        _logger.SyncCompleted(job.CorrelationId ?? job.Id.ToString(), account.Id, candidates.Count, entities.Count,
            (long)(DateTime.UtcNow - startedAt).TotalMilliseconds);
        return new SyncResult(true, candidates.Count, entities.Count, null, null);
    }

    private async Task<SyncResult> SyncTrueLayerAsync(
        Domain.BankAccount account, SyncJob job, DateTime startedAt, CancellationToken ct,
        string? preAcquiredAccessToken = null)
    {
        if (account.TrueLayerConnectionId is null)
            throw new InvalidOperationException($"TrueLayer account {account.Id} has no connection id.");

        var connectionId = account.TrueLayerConnectionId.Value;
        // At reconnect the caller passes the freshly-exchanged access token, which still carries an
        // active SCA session — the only token that can pull transaction history from strict banks
        // (e.g. AIB). A refreshed background token cannot, so fall back to it only when none given.
        var accessToken = preAcquiredAccessToken
            ?? await AcquireTrueLayerAccessTokenAsync(connectionId, job, account.Id, ct);

        var connection = await _truelayerConnections.GetByIdUnscopedAsync(connectionId, ct)
            ?? throw new InvalidOperationException($"TrueLayer connection {connectionId} not found.");

        var provider = _providerFactory.Resolve("truelayer");

        // Per-account watermark, NOT connection.LastSyncAt: a connection can back several
        // accounts, and a shared timestamp lets the first-synced account starve the others'
        // fetch windows (accounts added later never received their initial history import).
        var since = account.LastTransactionSyncAt;

        // Credit cards live behind the /data/v1/cards endpoint family — the accounts
        // endpoints return 404 for them, so both transactions and balance must route on it.
        var isCard = account.ProductType == TrueLayerAdapter.CardProductType;

        IReadOnlyList<Domain.Transaction> entities;
        int candidateCount;
        try
        {
            var (candidates, _) = isCard && provider is TrueLayerAdapter cardAdapter
                ? await cardAdapter.SyncCardTransactionsAsync(
                    accessToken, account.ExternalAccountId, account.Id, account.UserId, since, ct)
                : await provider.SyncTransactionsAsync(
                    accessToken, account.ExternalAccountId, account.Id, account.UserId, since, ct);

            entities = await PersistAndReconcileAsync(account.Id, candidates, ct);
            candidateCount = candidates.Count;

            account.LastTransactionSyncAt = DateTime.UtcNow;

            // Kept for display/reaper purposes; no longer drives fetch windows.
            connection.LastSyncAt = DateTime.UtcNow;
            await _truelayerConnections.UpdateAsync(connection, ct);
        }
        catch (Infrastructure.TrueLayer.TrueLayerException ex)
            when (ex.StatusCode == 403 && ex.Message.Contains("access_denied", StringComparison.OrdinalIgnoreCase))
        {
            // Strong Customer Authentication wall: some banks (notably AIB) deny background
            // transaction access made with a refreshed token — only a user-present flow can pull
            // history. Balance access still works, so degrade to a balance-only sync instead of
            // hard-failing, which would otherwise flap the account to "failed" every cycle.
            // LastSyncAt is deliberately not advanced so a later user-present sync can still
            // backfill transactions from the same point.
            entities = [];
            candidateCount = 0;
        }

        // Refresh the live balance — TrueLayer balances can move independently of
        // dedup'd transactions (e.g. an overdraft on AIB), so re-query. On failure or an
        // empty result keep the prior balance (matching the Monobank path) — zeroing it
        // would record a phantom drop in every consumer, net-worth snapshots included.
        decimal? latestBalance = null;
        try
        {
            if (isCard)
            {
                var cardBal = await _truelayerClient.GetCardBalanceAsync(accessToken, account.ExternalAccountId, ct);
                // Card "current" is the outstanding amount owed — exactly the stored
                // convention for credit accounts.
                latestBalance = cardBal?.Current;
                if (cardBal?.CreditLimit is not null)
                    account.CreditLimit = cardBal.CreditLimit;
            }
            else
            {
                var bal = await _truelayerClient.GetBalanceAsync(accessToken, account.ExternalAccountId, ct);
                latestBalance = bal?.Current;
            }
        }
        catch (Infrastructure.TrueLayer.TrueLayerException)
        {
            // Best-effort — keep the prior balance if the balance endpoint trips.
        }

        account.MarkActive(latestBalance ?? account.CurrentBalance ?? 0m);
        await _accounts.UpdateAsync(account, ct);

        var lastTxDate = entities.Count > 0
            ? entities.Max(t => t.PostedDate ?? t.TransactionDate)
            : (DateTime?)null;

        job.MarkSuccess(candidateCount, entities.Count, lastTxDate);
        await _syncJobs.UpdateAsync(job, ct);

        var durationMs = (long)(DateTime.UtcNow - startedAt).TotalMilliseconds;
        _logger.SyncCompleted(job.CorrelationId ?? job.Id.ToString(), account.Id,
            candidateCount, entities.Count, durationMs);

        return new SyncResult(true, candidateCount, entities.Count, null, null);
    }

    /// <summary>
    /// Acquires a fresh access token for the connection via <see cref="ITrueLayerTokenRefreshService"/>,
    /// which serializes the refresh-token exchange across every caller in the process (this per-account
    /// sync and the account-discovery pass alike).
    /// </summary>
    private async Task<string> AcquireTrueLayerAccessTokenAsync(
        Guid connectionId, SyncJob job, Guid accountId, CancellationToken ct)
    {
        _logger.CredentialAccessed(job.CorrelationId ?? job.Id.ToString(), accountId);
        return await _trueLayerTokenRefresh.AcquireAccessTokenAsync(connectionId, ct);
    }

    private enum FailureKind
    {
        /// <summary>The provider rejected the credential or consent: flag the account for reconnection.</summary>
        Reauth,

        /// <summary>Throttle, provider 5xx, network or timeout: self-healing, no state change, no alert.</summary>
        Transient,

        /// <summary>
        /// The provider refused a data call with 401/403. Not proof the consent is gone, so the account
        /// is only marked failed, but the user is still pointed at the credential.
        /// </summary>
        CredentialSuspect,

        /// <summary>Anything else: once the account's next sync fails too, it is marked failed and the user is told.</summary>
        Other,
    }

    private const int ServerErrorStatus = 500;

    private static readonly HashSet<string> LocalFailureCodes =
    [
        "MONOBANK_PARSE_ERROR",
        "TRUELAYER_PARSE_ERROR",
        "TRUELAYER_NOT_CONFIGURED",
    ];

    private static bool IsUpstreamServerError(ApiException ex) =>
        ex.StatusCode >= ServerErrorStatus && !LocalFailureCodes.Contains(ex.ErrorCode);

    /// <summary>
    /// The Enable Banking consent end, read only for a refusal (401, 403, 422) that could mean the consent ran out.
    /// Null when it cannot be read: this runs before the bookkeeping that frees the claim, so a failed read must
    /// never stop that bookkeeping.
    /// </summary>
    private async Task<DateTime?> ReadConsentEndForRefusalAsync(Domain.BankAccount account, Exception ex, Guid accountId, SyncJob job)
    {
        if (account.EnableBankingConnectionId is not { } connectionId
            || ex is not EnableBankingException { StatusCode: 401 or 403 or 422 })
            return null;
        try
        {
            return (await _enableBankingConnections.GetByIdUnscopedAsync(connectionId, CancellationToken.None))?.ConnectionExpiresAt;
        }
        catch (Exception readEx)
        {
            _logger.SyncFailed(job.CorrelationId ?? job.Id.ToString(), accountId, ConsentReadFailedCode, readEx.Message, job.RetryCount);
            return null;
        }
    }

    /// <summary>
    /// Shadow mode: the sync's own classification, which decides its alert and account status while the provider is
    /// not in <see cref="ConnectionHealthOptions.ActiveProviders"/>.
    /// Classifies a failed sync from the typed exception (<see cref="TrueLayerException"/> /
    /// <see cref="MonobankException"/> status and code, then the shared network/timeout/5xx
    /// classifier) rather than from message text. Only an expired/revoked TrueLayer consent is still
    /// read from the message, because TrueLayer reports it as <c>invalid_grant</c> in the response body.
    /// </summary>
    private static (string? Code, FailureKind Kind) Classify(Exception ex, string provider, DateTime? consentEnd = null)
    {
        switch (ex)
        {
            case MonobankException mono:
                return mono.ErrorCode switch
                {
                    "MONOBANK_TOKEN_INVALID" => (mono.ErrorCode, FailureKind.Reauth),
                    "MONOBANK_RATE_LIMITED" => (mono.ErrorCode, FailureKind.Transient),
                    _ when IsUpstreamServerError(mono) => (mono.ErrorCode, FailureKind.Transient),
                    _ => (mono.ErrorCode, FailureKind.Other),
                };

            case TrueLayerException tl:
                // Expired/revoked consent is a re-consent condition, not a transient failure. Map it to
                // the canonical reauth code so the account is flagged for reconnection and the scheduler
                // stops retrying it every cycle.
                if (tl.Message.Contains("invalid_grant", StringComparison.OrdinalIgnoreCase)
                    || tl.Message.Contains("consent has expired", StringComparison.OrdinalIgnoreCase)
                    || tl.Message.Contains("has been revoked", StringComparison.OrdinalIgnoreCase))
                    return ("ITEM_LOGIN_REQUIRED", FailureKind.Reauth);

                if (IsUpstreamServerError(tl))
                    return (tl.ErrorCode, FailureKind.Transient);

                return tl.StatusCode switch
                {
                    429 => (tl.ErrorCode, FailureKind.Transient),
                    401 or 403 => (tl.ErrorCode, FailureKind.CredentialSuspect),
                    _ => (tl.ErrorCode, FailureKind.Other),
                };

            case EnableBankingException eb:
                return eb.StatusCode switch
                {
                    429 => (eb.ErrorCode, FailureKind.Transient),
                    >= 500 => (eb.ErrorCode, FailureKind.Transient),
                    // A refusal once the consent's end has passed is the consent lost, as the health policy reads it.
                    401 or 403 or 422 when consentEnd is { } end && DateTime.UtcNow >= end
                        => (EnableBankingFailureClassifier.ConsentLostCode, FailureKind.Reauth),
                    401 or 403 or 422 => (eb.ErrorCode, FailureKind.CredentialSuspect),
                    _ => (eb.ErrorCode, FailureKind.Other),
                };
        }

        if (JobFailureTransientClassifier.IsTransient(ex))
            return (provider switch
            {
                "monobank" => "MONOBANK_UNAVAILABLE",
                EnableBankingAdapter.Name => EnableBankingFailureClassifier.UnavailableCode,
                _ => "TRUELAYER_UNAVAILABLE",
            }, FailureKind.Transient);

        return (null, FailureKind.Other);
    }

    private const int MaxLastSyncErrorLength = 500;
    private const string ClaimReleaseFailedCode = "SYNC_CLAIM_RELEASE_FAILED";
    private const string JobUpdateFailedCode = "SYNC_JOB_UPDATE_FAILED";
    private const string ConsentReadFailedCode = "SYNC_CONSENT_READ_FAILED";

    /// <summary>
    /// What <c>LastSyncError</c> records: the error code, plus Monobank's status and body, so a
    /// persistently failing account carries its cause.
    /// </summary>
    private static string? DescribeFailure(string? errorCode, Exception ex)
    {
        if (ex is not MonobankException)
            return errorCode;

        var detail = $"{errorCode}: {ex.Message}";
        return detail.Length <= MaxLastSyncErrorLength ? detail : detail[..MaxLastSyncErrorLength];
    }

    private static void Settle(Domain.Transaction row, TransactionCandidate candidate)
    {
        row.IsPending = false;
        row.PostedDate = candidate.PostedDate ?? row.PostedDate ?? row.TransactionDate;
    }

    /// <summary>
    /// Persists newly-synced candidates (deduplicated) and then retires any existing pending
    /// row that now has a settled/posted twin, so pending transactions don't linger as stale
    /// duplicates once they clear. See <see cref="PendingReconciler"/>.
    /// </summary>
    private async Task<IReadOnlyList<Domain.Transaction>> PersistAndReconcileAsync(
        Guid accountId, IEnumerable<TransactionCandidate> candidates, CancellationToken ct)
    {
        var candidateList = candidates as IReadOnlyList<TransactionCandidate> ?? candidates.ToList();
        var existingRows = (await _transactions.GetByAccountIdUnscopedAsync(accountId, ct)).ToList();
        // Dedup against ALL hashes — including soft-deleted rows, which still occupy the unique
        // (AccountId, UniqueHash) index — not just the active rows above. Missing a soft-deleted
        // hash here re-inserts it and violates the constraint, poisoning the whole batch.
        var existingHashes = (await _transactions.GetAllUniqueHashesByAccountIdUnscopedAsync(accountId, ct)).ToHashSet();

        // Settle in place: a Monobank hold keeps its date when it clears, so the settled
        // version hashes identically to the stored pending row. Dedup then discards the
        // settled copy and the row would stay IsPending forever — flip it here instead.
        var pendingByHash = existingRows
            .Where(t => t.IsPending)
            .ToDictionary(t => t.UniqueHash);
        var settledInPlace = new List<Domain.Transaction>();
        if (pendingByHash.Count > 0)
        {
            foreach (var candidate in candidateList.Where(c => !c.IsPending))
            {
                var hash = _dedup.ComputeHash(
                    candidate.AccountId, candidate.Amount, candidate.HashDate, candidate.Description);
                if (hash is not null && pendingByHash.TryGetValue(hash, out var row))
                {
                    Settle(row, candidate);
                    settledInPlace.Add(row);
                }
            }
        }

        // A pending row the reconciler retired keeps its hash on the unique index, so its settled copy
        // would be dropped below as a duplicate and the payment lost for good (#1229). Reactivate the
        // row and settle it instead; it joins the account's active rows for the reconciliation pass.
        var retiredByHash = (await _transactions.GetRetiredPendingByAccountIdUnscopedAsync(accountId, ct))
            .ToDictionary(t => t.UniqueHash);
        if (retiredByHash.Count > 0)
        {
            foreach (var candidate in candidateList.Where(c => !c.IsPending))
            {
                var hash = _dedup.ComputeHash(
                    candidate.AccountId, candidate.Amount, candidate.HashDate, candidate.Description);
                if (hash is not null && retiredByHash.Remove(hash, out var row))
                {
                    row.IsActive = true;
                    row.DeletedAt = null;
                    Settle(row, candidate);
                    existingRows.Add(row);
                    settledInPlace.Add(row);
                }
            }
        }

        if (settledInPlace.Count > 0)
            await _transactions.SaveChangesAsync(ct);

        var entities = _dedup.FilterDuplicates(candidateList, existingHashes)
            .Select(_dedup.ToEntity)
            // Guard against duplicate hashes *within* a single provider batch (e.g. a pending and
            // booked copy that hash alike) — FilterDuplicates only compares against existing rows.
            .GroupBy(e => e.UniqueHash)
            .Select(g => g.First())
            .ToList();
        if (entities.Count > 0)
            await _transactions.AddRangeAsync(entities, ct);

        var stale = PendingReconciler.SelectStalePending(existingRows, entities, settledInPlace, retiredByHash.Values);
        if (stale.Count > 0)
        {
            var now = DateTime.UtcNow;
            foreach (var t in stale)
            {
                t.IsActive = false;
                t.DeletedAt = now;
            }
            await _transactions.SaveChangesAsync(ct);
        }

        return entities;
    }
}
