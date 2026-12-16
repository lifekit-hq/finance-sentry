namespace FinanceSentry.Modules.Companion.Application.Services;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Companion.Domain;
using FinanceSentry.Modules.Companion.Domain.Repositories;

public sealed class SyncFailureReconciler(
    IMaterialAlertReader alerts,
    INotificationSettingRepository settings,
    ICompanionEventRepository events,
    IMaterialityPolicy policy) : ISyncFailureReconciler
{
    public async Task<IReadOnlyList<CompanionEvent>> ReconcileAsync(
        IReadOnlyList<CompanionEvent> candidates, CancellationToken ct = default)
    {
        // A Dormant notice is about a failure too: once the connection syncs again its alert resolves and the line is dropped.
        var syncFailures = candidates
            .Where(e => e.Kind is CompanionEventKind.SyncFailure or CompanionEventKind.ConnectionDormant
                && policy.AlertIdFromDedupKey(e.DedupKey) is not null)
            .ToList();
        if (syncFailures.Count == 0)
        {
            return candidates;
        }

        var open = await alerts.GetOpenIdsAsync(
            [.. syncFailures.Select(e => policy.AlertIdFromDedupKey(e.DedupKey)!.Value).Distinct()], ct);

        var now = DateTimeOffset.UtcNow;
        var dropped = new HashSet<Guid>();
        foreach (var evt in syncFailures)
        {
            if (!open.Contains(policy.AlertIdFromDedupKey(evt.DedupKey)!.Value))
            {
                var read = evt.Disposition;
                evt.Disposition = EventDisposition.Expired;
                evt.LastError = "alert no longer open before delivery";
                await events.TryUpdateUnscopedAsync(evt, read, ct);
                dropped.Add(evt.Id);
            }
            else if (evt.Disposition == EventDisposition.HeldForDigest)
            {
                // The alert is a single row that stays open for the whole outage, so its age is how long the source
                // has been failing; capture-time staleness only saw bank accounts and never looked again.
                var mode = (await settings.GetOrDefaultUnscopedAsync(evt.UserId, ct)).Mode;
                if (policy.DispositionFor(mode, evt.Kind, now - evt.OccurredAt) == EventDisposition.Pending)
                {
                    evt.Disposition = EventDisposition.Pending;
                    if (!await events.TryUpdateUnscopedAsync(evt, EventDisposition.HeldForDigest, ct))
                    {
                        dropped.Add(evt.Id);
                    }
                }
            }
        }

        return [.. candidates.Where(e => !dropped.Contains(e.Id))];
    }
}
