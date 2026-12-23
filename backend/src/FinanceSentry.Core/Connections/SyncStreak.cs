namespace FinanceSentry.Core.Connections;

/// <summary>One subject's streak of consecutive days synced without owner action.</summary>
/// <param name="CurrentDays">Counted days since the last reset, as of the day asked.</param>
/// <param name="LongestDays">The longest run ever counted.</param>
/// <param name="LastResetReason">Why the streak last ended (<see cref="SyncStreakRules"/>); null if it never has.</param>
/// <param name="LastResetOn">The day it last ended; null if it never has.</param>
/// <param name="TrackedSince">The first day with a record; null if there is none.</param>
/// <param name="AwaitingReconsent">The consent lapsed and no sync has succeeded since: the run is held, not running.</param>
/// <param name="AwaitingOwner">
/// An owner action ended the run and no sync has succeeded since: the owner's next reconnect answers it rather than
/// ending the run again.
/// </param>
public sealed record SyncStreak(
    int CurrentDays, int LongestDays, string? LastResetReason, DateOnly? LastResetOn, DateOnly? TrackedSince,
    bool AwaitingReconsent = false, bool AwaitingOwner = false)
{
    public static readonly SyncStreak None = new(0, 0, null, null, null);

    public bool MeetsTarget => CurrentDays >= SyncStreakRules.TargetDays && !AwaitingReconsent;
}
