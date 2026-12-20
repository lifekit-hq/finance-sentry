namespace FinanceSentry.Core.Connections;

/// <summary>
/// Turns a subject's daily sync record into its streak. Each day from the first record up to the day asked is one of:
/// <list type="bullet">
/// <item>owner action (<see cref="SyncDay.OwnerActionCode"/>): the streak ends, whether or not a sync succeeded after
/// the owner fixed it that day; it restarts the next day;</item>
/// <item>synced (<see cref="SyncDay.Succeeded"/>): +1;</item>
/// <item>excused (<see cref="SyncDay.ConsentLapse"/> and no success): the streak holds, the day is not counted;</item>
/// <item>anything else, including a day with no record at all: missed, the streak ends.</item>
/// </list>
/// A day asked about that has no success yet is not judged: the day is still open.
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

        for (var day = first; day <= today; day = day.AddDays(1))
        {
            byDay.TryGetValue(day, out var record);

            if (record?.OwnerActionCode is { } code)
                Reset(day, SyncStreakRules.OwnerActionReasonPrefix + code);
            else if (record is { Succeeded: true })
                longest = Math.Max(longest, ++current);
            else if (record is { ConsentLapse: true })
                continue;
            else if (day < today)
                Reset(day, SyncStreakRules.MissedSyncReason);
        }

        return new SyncStreak(current, longest, reason, resetOn, first);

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
