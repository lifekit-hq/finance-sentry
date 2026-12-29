namespace FinanceSentry.Modules.Alerts.Infrastructure.Persistence;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Connections;
using FinanceSentry.Modules.Alerts.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Folds each evaluated sync attempt, each manual data fix and each reconnect the owner made into its subject's row for
/// the UTC day. A singleton because the connection-health recorder is one, which also makes its fold gates hold for
/// every sync in the process; it opens its own scope, so its write never joins the sync's unit of work. Background syncs
/// have no person in scope, so every read here opts out of the Owner filter and matches the row by its own owner.
/// </summary>
public sealed class SyncDayRecorder(IServiceScopeFactory scopes) : ISyncDayRecorder
{
    private const int UniqueViolationRetries = 1;

    // Subjects that share a gate only wait for each other's fold, one short read and write.
    private const int FoldGateCount = 64;

    private readonly SemaphoreSlim[] _foldGates =
        [.. Enumerable.Range(0, FoldGateCount).Select(_ => new SemaphoreSlim(1, 1))];

    public async Task RecordAsync(
        ConnectionHealthSubject subject,
        ConnectionHealthEvaluation evaluation,
        ProviderFailure? failure,
        bool countsAsSync,
        DateTimeOffset at,
        CancellationToken ct = default)
    {
        var succeeded = failure is null && countsAsSync;
        var consentLapse = false;
        string? ownerAction = null;
        if (failure is not null && evaluation.Health.State == ConnectionHealthState.ActionRequired)
        {
            var code = failure.Code ?? evaluation.Health.LastFailureCode ?? "UNKNOWN";
            if (SyncStreakRules.IsReconsent(code) && await WasWarnedAsync(subject, at, ct))
                consentLapse = true;
            else
                ownerAction = code;
        }

        if (!succeeded && !consentLapse && ownerAction is null)
            return;

        var day = DateOnly.FromDateTime(at.UtcDateTime);
        await FoldAsync(subject, day, succeeded, consentLapse, ownerAction, backdated: false, ct);

        // A loss confirmed on a later UTC day began at the first refusal. Without the mark that day, if it had no sync,
        // would read as a missed sync, and a warned re-consent would end the streak it is excused from.
        if ((consentLapse || ownerAction is not null)
            && evaluation.Previous is { State: not ConnectionHealthState.ActionRequired, SuspectSince: { } suspectSince }
            && DateOnly.FromDateTime(suspectSince.UtcDateTime) is var suspectDay && suspectDay < day)
        {
            await FoldAsync(subject, suspectDay, false, consentLapse, ownerAction, backdated: true, ct);
        }
    }

    public Task RecordDataFixAsync(ConnectionHealthSubject subject, DateTimeOffset at, CancellationToken ct = default) =>
        FoldAsync(
            subject, DateOnly.FromDateTime(at.UtcDateTime), false, false, SyncStreakRules.DataFixCode, backdated: false, ct);

    public async Task<ConnectionHealthSubject?> RecordDataFixAsync(Guid subjectId, DateTimeOffset at, CancellationToken ct = default)
    {
        ConnectionHealthSubject? subject;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AlertsDbContext>();
            subject = await db.SyncDays.IgnoreQueryFilters([OwnerQueryFilter.Name]).AsNoTracking()
                .Where(r => r.SubjectId == subjectId)
                .OrderByDescending(r => r.Day)
                .Select(r => new ConnectionHealthSubject(r.Provider, r.Kind, r.SubjectId, r.UserId, null, null))
                .FirstOrDefaultAsync(ct);
        }

        if (subject is not null)
            await RecordDataFixAsync(subject, at, ct);
        return subject;
    }

    public async Task RecordReconnectAsync(
        Guid userId, Guid subjectId, Guid? connectionId, DateTimeOffset at, CancellationToken ct = default)
    {
        var day = DateOnly.FromDateTime(at.UtcDateTime);
        List<SyncDayRecord> rows;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AlertsDbContext>();
            rows = await db.SyncDays.IgnoreQueryFilters([OwnerQueryFilter.Name]).AsNoTracking()
                .Where(r => r.UserId == userId && r.SubjectId == subjectId && r.Day <= day)
                .ToListAsync(ct);
        }

        if (rows.Count == 0)
            return;

        var streak = SyncStreakCalculator.Compute(
            rows.Select(r => new SyncDay(r.Day, r.Succeeded, r.ConsentLapse, r.OwnerActionCode)), day);
        if (streak.AwaitingOwner || streak.AwaitingReconsent)
            return;

        var latest = rows.OrderByDescending(r => r.Day).First();
        var subject = new ConnectionHealthSubject(latest.Provider, latest.Kind, subjectId, userId, ConnectionId: connectionId);
        if (await WasWarnedAsync(subject, at, ct))
            return;

        await FoldAsync(subject, day, false, false, SyncStreakRules.ReconnectCode, backdated: false, ct);
    }

    /// <param name="backdated">
    /// The mark is for the day the confirmed loss began: a day that synced before the first refusal keeps its success
    /// unmarked, since the loss was confirmed only after it.
    /// </param>
    private async Task FoldAsync(
        ConnectionHealthSubject subject,
        DateOnly day,
        bool succeeded,
        bool consentLapse,
        string? ownerAction,
        bool backdated,
        CancellationToken ct)
    {
        // Each account of a connection also folds the connection's day, and the accounts sync side by side (one Hangfire
        // job each, two workers), so two accounts finishing together would both find no row and both insert it. The retry
        // below folds the refused insert in, but EF Core has already logged it at Error, and the nightly sandbox sync fails
        // on any Error log.
        var key = HashCode.Combine(subject.UserId, subject.Provider, subject.Kind, subject.Id, day);
        var gate = _foldGates[(uint)key % FoldGateCount];
        await gate.WaitAsync(ct);
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AlertsDbContext>();
                var row = await db.SyncDays.IgnoreQueryFilters([OwnerQueryFilter.Name]).SingleOrDefaultAsync(
                    r => r.UserId == subject.UserId && r.Provider == subject.Provider && r.Kind == subject.Kind
                        && r.SubjectId == subject.Id && r.Day == day,
                    ct);
                if (row is null)
                {
                    row = new SyncDayRecord
                    {
                        UserId = subject.UserId,
                        Provider = subject.Provider,
                        Kind = subject.Kind,
                        SubjectId = subject.Id,
                        Day = day,
                    };
                    db.SyncDays.Add(row);
                }
                else if (backdated && row.Succeeded)
                {
                    return;
                }

                row.Succeeded |= succeeded;
                row.ConsentLapse |= consentLapse;
                row.OwnerActionCode ??= ownerAction;

                try
                {
                    await db.SaveChangesAsync(ct);
                    return;
                }
                catch (DbUpdateException) when (attempt < UniqueViolationRetries)
                {
                    // The gate holds only in this process: a writer in another one created the day's row first. Fold into
                    // it on the next pass.
                }
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<bool> WasWarnedAsync(ConnectionHealthSubject subject, DateTimeOffset at, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AlertsDbContext>();
        var connectionId = subject.ConnectionId ?? subject.Id;
        var since = at.AddDays(-SyncStreakRules.ReconsentWarningDays);
        return await db.Alerts.IgnoreQueryFilters([OwnerQueryFilter.Name]).AsNoTracking().AnyAsync(
            a => a.UserId == subject.UserId && a.Type == AlertType.ConsentExpiring && a.ReferenceId == connectionId
                && a.CreatedAt >= since,
            ct);
    }
}
