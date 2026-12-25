namespace FinanceSentry.Modules.BankSync.API.Controllers;

using FinanceSentry.Core.Api;
using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Connections;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Exceptions;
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
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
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
    ILogger<BankSyncController> logger,
    IBankAccountRepository accounts,
    ITransactionRepository transactions,
    IBackgroundJobClient backgroundJobs,
    IRecurringJobManager recurringJobs,
    ISyncJobRepository syncJobs,
    ITransactionSyncCoordinator coordinator,
    FinanceSentry.Core.Interfaces.IAlertGeneratorService alerts,
    IAccountLifecycle lifecycle,
    IHostEnvironment environment,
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
        Response.Cookies.Append(TrueLayerStateCookie, result.Reference, TrueLayerStateCookieOptions(
            DateTimeOffset.UtcNow.Add(TrueLayerStateCookieLifetime)));
        return Ok(result);
    }

    // ── GET /api/v1/accounts/truelayer/callback?code=&state=&error= ──────────
    //
    // Public endpoint hit by TrueLayer after the user consents at their bank.
    // Allows anonymous access; identifies the connection by the 'state' parameter and
    // finalizes only when the browser presents the state cookie set when that same
    // user started the flow (the correlation-cookie pattern of ASP.NET Core's OAuth
    // handlers). The auth cookies are SameSite=Strict and never ride the bank's
    // cross-site redirect, so the state cookie is SameSite=Lax.

    private const string TrueLayerStateCookie = "fs_truelayer_state";
    private static readonly TimeSpan TrueLayerStateCookieLifetime = TimeSpan.FromMinutes(15);

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingPolicies.Anonymous)]
    [HttpGet("truelayer/callback")]
    public async Task<IActionResult> TrueLayerCallback(
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromQuery] string? error,
        CancellationToken ct = default)
    {
        var frontendBase = trueLayerOptions.Value.FrontendRedirectBase.TrimEnd('/');

        var boundState = Request.Cookies[TrueLayerStateCookie];
        Response.Cookies.Delete(TrueLayerStateCookie, TrueLayerStateCookieOptions(expires: null));

        if (!string.IsNullOrEmpty(error))
            return Redirect($"{frontendBase}/accounts/list?connectError={Uri.EscapeDataString(error)}");

        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state))
            return Redirect($"{frontendBase}/accounts/list?connectError=MISSING_CODE_OR_STATE");

        if (!string.Equals(boundState, state, StringComparison.Ordinal))
        {
            logger.LogWarning("TrueLayer callback state does not match the connect flow started in this browser.");
            return Redirect($"{frontendBase}/accounts/list?connectError=TRUELAYER_STATE_MISMATCH");
        }

        return await FinishCallbackAsync(
            frontendBase, "truelayer", TrueLayerConnectFailedCode,
            () => finalizeTrueLayerConnectHandler.Handle(new FinalizeTrueLayerConnectCommand(state, code), ct), ct);
    }

    // ── POST /api/v1/accounts/enablebanking/connect ──────────────────────────
    // Starts a consent at the configured bank (Revolut) and returns the address the person opens, on their phone for
    // the card: Revolut offers a credit card only when the approval runs in its mobile app.

    private const string EnableBankingStateCookie = "fs_enablebanking_state";

    [Authorize(Policy = AuthPolicies.RequireConnectionsManage)]
    [HttpPost("enablebanking/connect")]
    public async Task<IActionResult> BeginEnableBankingConnect(CancellationToken ct)
    {
        var result = await beginEnableBankingConnectHandler.Handle(new BeginEnableBankingConnectCommand(User.RequireUserId()), ct);
        Response.Cookies.Append(EnableBankingStateCookie, result.Reference, TrueLayerStateCookieOptions(
            DateTimeOffset.UtcNow.Add(TrueLayerStateCookieLifetime)));
        return Ok(result);
    }

    // ── GET /api/v1/accounts/enablebanking/callback?code=&state=&error= ─────
    // Same correlation-cookie pattern as the TrueLayer callback: finalizes only for the browser that started the flow.

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingPolicies.Anonymous)]
    [HttpGet("enablebanking/callback")]
    public async Task<IActionResult> EnableBankingCallback(
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromQuery] string? error,
        CancellationToken ct = default)
    {
        var frontendBase = enableBankingOptions.Value.FrontendRedirectBase.TrimEnd('/');
        var boundState = Request.Cookies[EnableBankingStateCookie];
        Response.Cookies.Delete(EnableBankingStateCookie, TrueLayerStateCookieOptions(expires: null));

        if (!string.IsNullOrEmpty(error))
            return Redirect($"{frontendBase}/accounts/list?connectError=ENABLEBANKING_CONSENT_REFUSED");
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state))
            return Redirect($"{frontendBase}/accounts/list?connectError=MISSING_CODE_OR_STATE");
        if (!string.Equals(boundState, state, StringComparison.Ordinal))
        {
            logger.LogWarning("Enable Banking callback state does not match the connect flow started in this browser.");
            return Redirect($"{frontendBase}/accounts/list?connectError=ENABLEBANKING_STATE_MISMATCH");
        }

        return await FinishCallbackAsync(
            frontendBase, "enablebanking", EnableBankingConnectFailedCode,
            () => finalizeEnableBankingConnectHandler.Handle(new FinalizeEnableBankingConnectCommand(state, code), ct), ct);
    }

    private const string TrueLayerConnectFailedCode = "TRUELAYER_CONNECT_FAILED";
    private const string EnableBankingConnectFailedCode = "ENABLEBANKING_CONNECT_FAILED";

    /// <summary>
    /// Runs a bank callback's finalize step. The bank sends the person's browser here, so a failure left to the API's
    /// JSON error handler shows them raw JSON instead of the app. Every failure lands on Accounts with a code: an API
    /// failure keeps its own (the provider's), anything else, such as a database write the store refused, gets
    /// <paramref name="failedCode"/>. A request the browser abandoned stays with the pipeline: no one reads its redirect.
    /// </summary>
    private async Task<IActionResult> FinishCallbackAsync(
        string frontendBase, string provider, string failedCode, Func<Task> finalize, CancellationToken ct)
    {
        try
        {
            await finalize();
            return Redirect($"{frontendBase}/accounts/list?connected={provider}");
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            var errorCode = ex is ApiException api ? api.ErrorCode : failedCode;
            logger.LogError(ex, "Bank callback finalization failed: provider={Provider}, code={ErrorCode}", provider, errorCode);
            return Redirect($"{frontendBase}/accounts/list?connectError={Uri.EscapeDataString(errorCode)}");
        }
    }

    private CookieOptions TrueLayerStateCookieOptions(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = environment.IsProduction(),
        SameSite = SameSiteMode.Lax,
        Expires = expires,
        Path = "/"
    };
}
