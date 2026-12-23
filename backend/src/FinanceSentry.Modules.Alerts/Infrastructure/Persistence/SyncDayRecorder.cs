namespace FinanceSentry.Modules.Alerts.Infrastructure.Persistence;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Connections;
using FinanceSentry.Modules.Alerts.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Folds each evaluated sync attempt, and each manual data fix, into its subject's row for the UTC day. A singleton because the connection-health
/// recorder is one; it opens its own scope, so its write never joins the sync's unit of work. Background syncs have no
/// person in scope, so every read here opts out of the Owner filter and matches the row by its own owner.
/// </summary>
public sealed class SyncDayRecorder(IServiceScopeFactory scopes) : ISyncDayRecorder
{
    private const int UniqueViolationRetries = 1;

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
        if (failure is not null && (evaluation.Health.State == ConnectionHealthState.ActionRequired || IsDefinitiveCredentialLoss(failure)))
        {
            var code = failure.Code ?? evaluation.Health.LastFailureCode ?? "UNKNOWN";
            if (SyncStreakRules.IsReconsent(code) && await WasWarnedAsync(subject, at, ct))
                consentLapse = true;
            else
                ownerAction = code;
        }

        if (!succeeded && !consentLapse && ownerAction is null)
            return;

        await FoldAsync(subject, DateOnly.FromDateTime(at.UtcDateTime), succeeded, consentLapse, ownerAction, ct);
    }

    public Task RecordDataFixAsync(ConnectionHealthSubject subject, DateTimeOffset at, CancellationToken ct = default) =>
        FoldAsync(subject, DateOnly.FromDateTime(at.UtcDateTime), false, false, SyncStreakRules.DataFixCode, ct);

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

    private async Task FoldAsync(
        ConnectionHealthSubject subject, DateOnly day, bool succeeded, bool consentLapse, string? ownerAction, CancellationToken ct)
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
                    UserId = subject.UserId, Provider = subject.Provider, Kind = subject.Kind, SubjectId = subject.Id, Day = day,
                };
                db.SyncDays.Add(row);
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
                // Another attempt of the same subject created the day's row first; fold into it on the next pass.
            }
        }
    }

    /// <summary>
    /// Owner action on the day of a definitive refusal itself, before the policy confirms it: the bank, account-discovery
    /// and Inzhur paths still park the account on that first refusal, so no later attempt may come to confirm it, and the
    /// day must still read as owner action, or as an excused re-consent, rather than a missed sync.
    /// </summary>
    private static bool IsDefinitiveCredentialLoss(ProviderFailure failure) =>
        failure is { Class: FailureClass.Credential, Strength: FailureStrength.Definitive };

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
