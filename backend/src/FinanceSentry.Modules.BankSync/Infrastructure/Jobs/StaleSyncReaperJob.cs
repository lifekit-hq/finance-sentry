namespace FinanceSentry.Modules.BankSync.Infrastructure.Jobs;

using Microsoft.Extensions.Logging;
using FinanceSentry.Modules.BankSync.Domain.Repositories;

/// <summary>
/// Crash recovery for the sync claim. A sync holds its account by moving it to "syncing"
/// (<see cref="IBankAccountRepository.TryClaimSyncUnscopedAsync"/>); a process kill (deploy/restart) or a crash
/// between the claim and completion leaves the account "syncing" and its <see cref="Domain.SyncJob"/>
/// "running", and the claim would refuse every later sync for that account.
///
/// No sync survives a process restart, so a sweep enqueued at startup (it runs on a Hangfire worker) fails the
/// jobs that started, and releases the accounts claimed, before this process started. A job or claim made
/// since belongs to a sync of this process and is left alone.
/// </summary>
public class StaleSyncReaperJob(
    ISyncJobRepository syncJobs,
    IBankAccountRepository accounts,
    ILogger<StaleSyncReaperJob> logger)
{
    private const string ReapedErrorCode = "STALE_JOB_REAPED";

    private readonly ISyncJobRepository _syncJobs = syncJobs;
    private readonly IBankAccountRepository _accounts = accounts;
    private readonly ILogger<StaleSyncReaperJob> _logger = logger;

    /// <summary>
    /// Startup entry-point (Hangfire): releases every sync the previous process left in flight, meaning one claimed
    /// before <paramref name="startedAt"/>, the moment this process queued the sweep. A sync started since then is
    /// this process's own.
    /// </summary>
    public async Task ExecuteAsync(DateTime startedAt, CancellationToken cancellationToken = default)
    {
        var reapedJobs = await _syncJobs.FailRunningUnscopedAsync(
            startedAt, "Sync did not complete and was reaped as stale.", ReapedErrorCode, cancellationToken);

        // An orphaned sync says nothing about the provider, so the account goes back to "active"
        // with no error instead of "failed", which would read as a provider failure.
        // For the same reason it records no connection-health attempt: the failure is ours (internal), so
        // the streak neither grows nor resets and no alert can follow (connection health, Option B, S2).
        var resetAccounts = await _accounts.ReleaseSyncClaimsUnscopedAsync(startedAt, cancellationToken);

        if (reapedJobs > 0 || resetAccounts > 0)
            _logger.LogWarning(
                "Stale-sync reaper reaped {Jobs} dangling job(s) and reset {Accounts} wedged account(s).",
                reapedJobs, resetAccounts);
    }
}
