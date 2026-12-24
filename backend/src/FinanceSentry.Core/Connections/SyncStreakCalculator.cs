namespace FinanceSentry.Core.Connections;

/// <summary>
/// Turns a subject's daily sync record into its streak. Each day from the first record up to the day asked is one of:
/// <list type="bullet">
/// <item>owner action (<see cref="SyncDay.OwnerActionCode"/>, a manual data fix included): the streak ends, whether or
/// not a sync succeeded after the owner fixed it that day; it restarts the next day;</item>
/// <item>synced (<see cref="SyncDay.Succeeded"/>): +1;</item>
/// <item>excused (<see cref="SyncDay.ConsentLapse"/> and no success): the streak holds, the day is not counted;</item>
/// <item>anything else, including a day with no record at all: missed, the streak ends.</item>
/// </list>
/// A lapse or an owner action lasts until the next success, not just its own day: a parked account is not synced and so
/// records nothing while it waits for the owner. A day asked about that has no success yet is not judged: it is still open.
/// </summary>
public static class SyncStreakCalculator
{
    public static SyncStreak Compute(IEnumerable<SyncDay> days, DateOnly today)
    {
        var byDay = days.Where(d => d.Day <= today).GroupBy(d => d.Day).ToDictionary(g => g.Key, g => Merge(g));
        if (byDay.Count == 0)
            return SyncStreak.None;

        var first = byDay.Keys.Min();
        int current = 0, longest = 0;
        string? reason = null;
        DateOnly? resetOn = null;
        bool awaitingReconsent = false, awaitingOwner = false;

        for (var day = first; day <= today; day = day.AddDays(1))
        {
            byDay.TryGetValue(day, out var record);

            // A failure repeated under a lapse already excused is the same lapse, however it was judged that day.
            var ownerAction = record?.OwnerActionCode;
            if (awaitingReconsent && SyncStreakRules.IsReconsent(ownerAction))
                ownerAction = null;

            if (ownerAction is not null)
            {
                Reset(day, SyncStreakRules.OwnerActionReason(ownerAction));
                awaitingOwner = record is not { Succeeded: true };
                awaitingReconsent = false;
            }
            else if (record is { Succeeded: true })
            {
                longest = Math.Max(longest, ++current);
                awaitingReconsent = awaitingOwner = false;
            }
            else if (record is { ConsentLapse: true } || awaitingReconsent)
            {
                awaitingReconsent = true;
            }
            else if (day < today && !awaitingOwner)
            {
                Reset(day, SyncStreakRules.MissedSyncReason);
            }
        }

        return new SyncStreak(current, longest, reason, resetOn, first, awaitingReconsent, awaitingOwner);

        void Reset(DateOnly day, string why)
        {
            current = 0;
            reason = why;
            resetOn = day;
        }
    }

    private static SyncDay Merge(IEnumerable<SyncDay> rows) =>
        rows.Aggregate((a, b) => new SyncDay(
            a.Day, a.Succeeded || b.Succeeded, a.ConsentLapse || b.ConsentLapse, a.OwnerActionCode ?? b.OwnerActionCode));
}
