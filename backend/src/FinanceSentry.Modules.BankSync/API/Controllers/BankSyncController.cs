namespace FinanceSentry.Modules.BankSync.API.Controllers;

using System.Net;
using FinanceSentry.Core.Api;
using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Connections;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Modules.BankSync.API.Extensions;
using FinanceSentry.Modules.BankSync.API.Responses;
using FinanceSentry.Modules.BankSync.API.Validation;
using FinanceSentry.Modules.BankSync.Application.Commands;
using FinanceSentry.Modules.BankSync.Infrastructure.TrueLayer;
using FinanceSentry.Modules.BankSync.Application.Queries;
using FinanceSentry.Modules.BankSync.Application.Services;
using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Modules.BankSync.Domain.Repositories;
using FinanceSentry.Modules.BankSync.Infrastructure.Jobs;
using Hangfire;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

[ApiController]
[Authorize]
[Route("accounts")]
public class BankSyncController(
    ICommandHandler<ConnectMonobankAccountCommand, ConnectMonobankResult> connectMonobankHandler,
    IQueryHandler<GetAccountsQuery, GetAccountsResult> getAccountsHandler,
    IQueryHandler<GetAllTransactionsQuery, AllTransactionsResult> allTransactionsHandler,
    IQueryHandler<ListTrueLayerProvidersQuery, IReadOnlyList<TrueLayerProviderDto>> listTrueLayerProvidersHandler,
    ICommandHandler<BeginTrueLayerConnectCommand, BeginTrueLayerConnectResult> beginTrueLayerConnectHandler,
    ICommandHandler<FinalizeTrueLayerConnectCommand, FinalizeTrueLayerConnectResult> finalizeTrueLayerConnectHandler,
    ICommandHandler<DisconnectInstitutionCommand, DisconnectInstitutionResult> disconnectInstitutionHandler,
    IOptions<TrueLayerOptions> trueLayerOptions,
    ICommandHandler<BeginEnableBankingConnectCommand, BeginEnableBankingConnectResult> beginEnableBankingConnectHandler,
    ICommandHandler<FinalizeEnableBankingConnectCommand, FinalizeEnableBankingConnectResult> finalizeEnableBankingConnectHandler,
    IOptions<FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking.EnableBankingOptions> enableBankingOptions,
    IBankAccountRepository accounts,
    ITransactionRepository transactions,
    IBackgroundJobClient backgroundJobs,
    IRecurringJobManager recurringJobs,
    ISyncJobRepository syncJobs,
    ITransactionSyncCoordinator coordinator,
    FinanceSentry.Core.Interfaces.IAlertGeneratorService alerts,
    IAccountLifecycle lifecycle,
    IEnumerable<ISyncDayRecorder>? syncDays = null,
    TimeProvider? time = null) : ControllerBase
{
    private readonly IBankAccountRepository _accounts = accounts;
    private readonly ITransactionRepository _transactions = transactions;
    private readonly IBackgroundJobClient _backgroundJobs = backgroundJobs;
    private readonly ISyncJobRepository _syncJobs = syncJobs;
    private readonly IQueryHandler<GetAllTransactionsQuery, AllTransactionsResult> _allTransactionsHandler = allTransactionsHandler;
    private readonly ITransactionSyncCoordinator _coordinator = coordinator;

    // ── GET /api/accounts ── T207 ────────────────────────────────────────────

    [HttpGet]
    public async Task<IActionResult> GetAccounts(
        [FromQuery] string? status = null,
        [FromQuery] string? currency = null,
        CancellationToken ct = default)
    {
        var result = await getAccountsHandler.Handle(
            new GetAccountsQuery(User.RequireUserId(), status, currency), ct);

        return Ok(result);
    }

    // ── GET /api/accounts/transactions ── T208-G ─────────────────────────────

    private const int MinTransactionsLimit = 1;
    private const int MaxTransactionsLimit = 200;

    [HttpGet("transactions")]
    public async Task<IActionResult> GetAllTransactions(
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 50,
        [FromQuery] string? from = null,
        [FromQuery] string? to = null,
        [FromQuery] string? transactionType = null,
        [FromQuery] List<Guid>? accountId = null,
        [FromQuery] List<string>? category = null,
        [FromQuery] decimal? minAmountUsd = null,
        [FromQuery] decimal? maxAmountUsd = null,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        var fromDateError = TransactionFilterValidator.ValidateDate(from, out var fromDate);
        if (fromDateError != null)
            return BadRequest(fromDateError);
        var toDateError = TransactionFilterValidator.ValidateDate(to, out var toDate);
        if (toDateError != null)
            return BadRequest(toDateError);

        var fromDateTime = fromDate?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var toDateTime = toDate?.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);

        var validationError = TransactionFilterValidator.ValidateDateRange(fromDateTime, toDateTime)
            ?? TransactionFilterValidator.ValidateAmountRange(minAmountUsd, maxAmountUsd)
            ?? TransactionFilterValidator.ValidateCategories(category)
            ?? TransactionFilterValidator.ValidateTransactionType(transactionType)
            ?? TransactionFilterValidator.ValidateSearch(search);
        if (validationError != null)
            return BadRequest(validationError);

        limit = Math.Clamp(limit, MinTransactionsLimit, MaxTransactionsLimit);

        var result = await _allTransactionsHandler.Handle(
            new GetAllTransactionsQuery(
                User.RequireUserId(),
                new PagedRequest(offset, limit),
                fromDateTime,
                toDateTime,
                transactionType,
                accountId,
                category,
                minAmountUsd,
                maxAmountUsd,
                search), ct);

        return Ok(PaginationExtensions.CreatePaginatedResponse(
            result.Transactions, result.TotalCount, result.Offset, result.Limit));
    }

    // ── GET /api/accounts/{accountId}/transactions ── T208 ───────────────────

    [HttpGet("{accountId:guid}/transactions")]
    public async Task<IActionResult> GetTransactions(
        Guid accountId,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 50,
        [FromQuery] string? from = null,
        [FromQuery] string? to = null,
        [FromQuery] string? transactionType = null,
        [FromQuery] List<string>? category = null,
        [FromQuery] decimal? minAmount = null,
        [FromQuery] decimal? maxAmount = null,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        var userId = User.RequireUserId();

        var account = await _accounts.GetByIdAsync(accountId, ct);
        if (account == null || account.UserId != userId)
            return NotFound(new ApiErrorBody("Account not found.", "ACCOUNT_NOT_FOUND"));

        var fromDateError = TransactionFilterValidator.ValidateDate(from, out var fromDate);
        if (fromDateError != null)
            return BadRequest(fromDateError);
        var toDateError = TransactionFilterValidator.ValidateDate(to, out var toDate);
        if (toDateError != null)
            return BadRequest(toDateError);

        var fromDateTime = fromDate?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var toDateTime = toDate?.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);

        var validationError = TransactionFilterValidator.ValidateDateRange(fromDateTime, toDateTime)
            ?? TransactionFilterValidator.ValidateAmountRange(minAmount, maxAmount)
            ?? TransactionFilterValidator.ValidateCategories(category)
            ?? TransactionFilterValidator.ValidateTransactionType(transactionType)
            ?? TransactionFilterValidator.ValidateSearch(search);
        if (validationError != null)
            return BadRequest(validationError);

        limit = Math.Clamp(limit, MinTransactionsLimit, MaxTransactionsLimit);

        var filter = new TransactionFilter(
            Categories: category,
            From: fromDateTime,
            To: toDateTime,
            TransactionType: transactionType,
            Search: search,
            MinAmount: minAmount,
            MaxAmount: maxAmount);

        var (txList, totalCount) = await _transactions.GetFilteredByAccountIdAsync(accountId, filter, offset, limit, ct);

        var items = txList.Select(t => new TransactionDto(
            t.Id,
            t.AccountId,
            t.Amount,
            t.TransactionDate,
            t.PostedDate,
            t.Description,
            t.TransactionType,
            t.MerchantCategory,
            t.IsPending,
            t.CreatedAt,
            account.Provider,
            account.AccountType
        )).ToList();

        return Ok(new TransactionPageResponse(
            account.Id.ToString(),
            account.BankName,
            account.Currency,
            items,
            totalCount,
            offset,
            limit,
            (offset + items.Count) < totalCount));
    }

    // ── POST /api/accounts/{accountId}/sync ── T308 ──────────────────────────

    [HttpPost("{accountId:guid}/sync")]
    public async Task<IActionResult> TriggerSync(Guid accountId, CancellationToken ct)
    {
        var userId = User.RequireUserId();

        var account = await _accounts.GetByIdAsync(accountId, ct);
        if (account == null || account.UserId != userId)
            return NotFound(new ApiErrorBody("Account not found.", "ACCOUNT_NOT_FOUND"));

        if (account.IsClosed)
            return Conflict(new ApiErrorBody("The account is retired; reopen it to sync again.", TransactionSyncCoordinator.ClosedCode));

        if (account.SyncStatus == "syncing")
            return Conflict(new ApiErrorBody("A sync is already in progress for this account.", "SYNC_IN_PROGRESS"));

        var hangfireJobId = _backgroundJobs.Enqueue<Infrastructure.Jobs.ScheduledSyncJob>(
            job => job.ExecuteManualSyncAsync(accountId));

        return Accepted(new SyncEnqueuedResponse(
            hangfireJobId,
            "Sync enqueued. Use GET /api/accounts/{accountId}/sync-status to track progress."));
    }

    // ── POST /api/accounts/{accountId}/reopen ── card lifecycle ──────────────

    /// <summary>
    /// Undoes a retirement (the provider still serves the account, or the person knows better): clears the closure and
    /// the absence mark so its balance counts again, and syncs it right away. The account's history was never removed.
    /// The person corrected what the sync concluded, so it is a manual data fix: the account's sync streak ends today.
    /// </summary>
    [Authorize(Policy = AuthPolicies.RequireConnectionsManage)]
    [HttpPost("{accountId:guid}/reopen")]
    public async Task<IActionResult> ReopenAccount(Guid accountId, CancellationToken ct)
    {
        var userId = User.RequireUserId();

        var account = await _accounts.GetByIdAsync(accountId, ct);
        if (account == null || account.UserId != userId)
            return NotFound(new ApiErrorBody("Account not found.", "ACCOUNT_NOT_FOUND"));

        if (!account.IsClosed && account.AbsentSince is null)
            return Conflict(new ApiErrorBody("The account is not retired.", "ACCOUNT_NOT_RETIRED"));

        // The fix is recorded first: if it cannot be, the reopen fails and is retried, rather than the streak counting on.
        await RecordDataFixAsync(account, ct);
        await lifecycle.ReopenAsync(account, ct);
        _backgroundJobs.Enqueue<Infrastructure.Jobs.ScheduledSyncJob>(job => job.ExecuteManualSyncAsync(accountId));

        return NoContent();
    }

    private async Task RecordDataFixAsync(BankAccount account, CancellationToken ct)
    {
        var subject = new ConnectionHealthSubject(account.Provider, nameof(BankAccount), account.Id, account.UserId);
        var at = (time ?? TimeProvider.System).GetUtcNow();
        foreach (var recorder in syncDays ?? [])
            await recorder.RecordDataFixAsync(subject, at, ct);
    }

    // ── GET /api/accounts/{accountId}/sync-status ── T309 ───────────────────

    [HttpGet("{accountId:guid}/sync-status")]
    public async Task<IActionResult> GetSyncStatus(Guid accountId, CancellationToken ct)
    {
        var userId = User.RequireUserId();

        var account = await _accounts.GetByIdAsync(accountId, ct);
        if (account == null || account.UserId != userId)
            return NotFound(new ApiErrorBody("Account not found.", "ACCOUNT_NOT_FOUND"));

        var latestJob = await _syncJobs.GetLatestByAccountIdAsync(accountId, ct);
        if (latestJob == null)
            return Ok(new SyncStatusResponse("never_synced", 0, 0, null, null, null, null));

        return Ok(new SyncStatusResponse(
            latestJob.Status,
            latestJob.TransactionCountFetched,
            latestJob.TransactionCountDeduped,
            latestJob.ErrorMessage,
            latestJob.CompletedAt,
            latestJob.StartedAt,
            latestJob.CompletedAt));
    }

    // ── DELETE /api/v1/accounts/institutions/{provider}/{institutionId} ──
    // Institution-level disconnect: removes a Monobank credential or TrueLayer
    // connection and cascades to every child sub-account, transaction, and alert.

    [Authorize(Policy = AuthPolicies.RequireConnectionsManage)]
    [HttpDelete("institutions/{provider}/{institutionId:guid}")]
    public async Task<IActionResult> DisconnectInstitution(string provider, Guid institutionId, CancellationToken ct)
    {
        var userId = User.RequireUserId();
        try
        {
            var result = await disconnectInstitutionHandler.Handle(
                new DisconnectInstitutionCommand(userId, provider, institutionId), ct);
            return Ok(new { removedAccounts = result.RemovedAccounts });
        }
        catch (InvalidOperationException ex)
        {
            return NotFound(new ApiErrorBody(ex.Message, "INSTITUTION_NOT_FOUND"));
        }
    }

    // ── DELETE /api/accounts/{accountId} ── T309-A ───────────────────────────

    [Authorize(Policy = AuthPolicies.RequireConnectionsManage)]
    [HttpDelete("{accountId:guid}")]
    public async Task<IActionResult> DeleteAccount(Guid accountId, CancellationToken ct)
    {
        var userId = User.RequireUserId();

        var account = await _accounts.GetByIdAsync(accountId, ct);
        if (account == null || account.UserId != userId)
            return NotFound(new ApiErrorBody("Account not found.", "ACCOUNT_NOT_FOUND"));

        await _transactions.SoftDeleteByAccountIdAsync(accountId, ct);
        await _accounts.DeleteAsync(accountId, ct);
        recurringJobs.RemoveIfExists(SyncAccountJob.IdFor(accountId));
        await alerts.DeleteAlertsForAccountAsync(accountId, ct);

        return NoContent();
    }

    // ── POST /api/accounts/monobank/connect ── T019 ──────────────────────────

    [Authorize(Policy = AuthPolicies.RequireConnectionsManage)]
    [HttpPost("monobank/connect")]
    public async Task<IActionResult> ConnectMonobank(
        [FromBody] ConnectMonobankRequest request, CancellationToken ct)
    {
        var result = await connectMonobankHandler.Handle(
            new ConnectMonobankAccountCommand(User.RequireUserId(), request.Token), ct);

        return StatusCode(201, result);
    }

    // ── GET /api/v1/accounts/truelayer/providers?country=ie ──────────────────

    [Authorize(Policy = AuthPolicies.RequireConnectionsManage)]
    [HttpGet("truelayer/providers")]
    public async Task<IActionResult> ListTrueLayerProviders(
        [FromQuery] string? country = "ie", CancellationToken ct = default)
    {
        _ = User.RequireUserId();
        var result = await listTrueLayerProvidersHandler.Handle(
            new ListTrueLayerProvidersQuery(country), ct);
        return Ok(result);
    }

    // ── POST /api/v1/accounts/truelayer/connect ──────────────────────────────

    [Authorize(Policy = AuthPolicies.RequireConnectionsManage)]
    [HttpPost("truelayer/connect")]
    public async Task<IActionResult> BeginTrueLayerConnect(
        [FromBody] BeginTrueLayerConnectRequest request, CancellationToken ct)
    {
        var result = await beginTrueLayerConnectHandler.Handle(
            new BeginTrueLayerConnectCommand(
                User.RequireUserId(), request.ProviderId, request.ProviderName), ct);
        return Ok(result);
    }

    // ── GET /api/v1/accounts/truelayer/callback?code=&state=&error= ──────────
    // Public endpoint hit by TrueLayer after the person consents at their bank; it finalizes nothing itself.

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingPolicies.Anonymous)]
    [HttpGet("truelayer/callback")]
    public IActionResult TrueLayerCallback(
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromQuery] string? error)
    {
        var frontendBase = trueLayerOptions.Value.FrontendRedirectBase.TrimEnd('/');
        if (!string.IsNullOrEmpty(error))
            return Redirect($"{frontendBase}/accounts/list?connectError={WebUtility.UrlEncode(error)}");
        return HandBackToApp(frontendBase, "truelayer", code, state);
    }

    // ── POST /api/v1/accounts/truelayer/finalize ─────────────────────────────

    [Authorize(Policy = AuthPolicies.RequireConnectionsManage)]
    [HttpPost("truelayer/finalize")]
    public async Task<IActionResult> FinalizeTrueLayerConnect([FromBody] FinalizeBankConnectRequest request)
    {
        var result = await finalizeTrueLayerConnectHandler.Handle(
            new FinalizeTrueLayerConnectCommand(User.RequireUserId(), request.State, request.Code), UnabandonedLink);
        return Ok(new FinalizeBankConnectResponse(result.AccountsConnected));
    }

    // ── POST /api/v1/accounts/enablebanking/connect ──────────────────────────
    // Starts a consent at the configured bank (Revolut) and returns the address the person opens, on their phone for
    // the card: Revolut offers a credit card only when the approval runs in its mobile app.

    [Authorize(Policy = AuthPolicies.RequireConnectionsManage)]
    [HttpPost("enablebanking/connect")]
    public async Task<IActionResult> BeginEnableBankingConnect(CancellationToken ct)
    {
        var result = await beginEnableBankingConnectHandler.Handle(new BeginEnableBankingConnectCommand(User.RequireUserId()), ct);
        return Ok(result);
    }

    // ── GET /api/v1/accounts/enablebanking/callback?code=&state=&error= ─────
    // Public endpoint hit by Enable Banking after the approval; like the TrueLayer callback it finalizes nothing itself.

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingPolicies.Anonymous)]
    [HttpGet("enablebanking/callback")]
    public IActionResult EnableBankingCallback(
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromQuery] string? error)
    {
        var frontendBase = enableBankingOptions.Value.FrontendRedirectBase.TrimEnd('/');
        if (!string.IsNullOrEmpty(error))
            return Redirect($"{frontendBase}/accounts/list?connectError=ENABLEBANKING_CONSENT_REFUSED");
        return HandBackToApp(frontendBase, "enablebanking", code, state);
    }

    // ── POST /api/v1/accounts/enablebanking/finalize ─────────────────────────

    [Authorize(Policy = AuthPolicies.RequireConnectionsManage)]
    [HttpPost("enablebanking/finalize")]
    public async Task<IActionResult> FinalizeEnableBankingConnect([FromBody] FinalizeBankConnectRequest request)
    {
        var result = await finalizeEnableBankingConnectHandler.Handle(
            new FinalizeEnableBankingConnectCommand(User.RequireUserId(), request.State, request.Code), UnabandonedLink);
        return Ok(new FinalizeBankConnectResponse(result.AccountsConnected));
    }

    /// <summary>
    /// The bank's code works once, and finalizing spends it before anything is stored. A person who leaves Accounts
    /// while the link finishes aborts the request, so the request's abort must not stop the link halfway.
    /// </summary>
    private static CancellationToken UnabandonedLink => CancellationToken.None;

    /// <summary>
    /// Sends the bank's answer on to Accounts, where the signed-in app finalizes the link through the authenticated
    /// finalize call, which finds only a pending connection of the person signed in. This request cannot tell who
    /// it is for: the auth cookies are SameSite=Strict and never ride the bank's cross-site redirect, and the bank may
    /// return to another browser than the one that pressed Connect (on an iPhone the bank's app opens Safari, while a
    /// home-screen app keeps cookies of its own), so a cookie set at Connect is no proof either.
    /// </summary>
    private RedirectResult HandBackToApp(string frontendBase, string provider, string? code, string? state)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state))
            return Redirect($"{frontendBase}/accounts/list?connectError=MISSING_CODE_OR_STATE");
        // WebUtility.UrlEncode, here and for the TrueLayer error, not Uri.EscapeDataString: CodeQL's open-redirect check
        // counts only the former as escaping, and the '+' it writes for a space reads back as a space in Angular's query.
        return Redirect(
            $"{frontendBase}/accounts/list?finishConnect={provider}&code={WebUtility.UrlEncode(code)}&state={WebUtility.UrlEncode(state)}");
    }
}
