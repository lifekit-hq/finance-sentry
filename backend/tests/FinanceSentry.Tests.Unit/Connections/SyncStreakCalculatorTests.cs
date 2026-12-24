namespace FinanceSentry.Tests.Unit.Connections;

using FinanceSentry.Core.Connections;
using FluentAssertions;
using Xunit;

/// <summary>
/// The sync streak (#1623, Done measure 1: every account 14 days in a row without owner action). Each case is a
/// month of one account's daily record in December 2026, with the streak worked out by hand; the day asked is always
/// 20 December.
/// </summary>
public class SyncStreakCalculatorTests
{
    private static readonly DateOnly Today = new(2026, 12, 20);

    private static DateOnly Dec(int day) => new(2026, 12, day);

    private static IEnumerable<SyncDay> Synced(int from, int to) =>
        Enumerable.Range(from, to - from + 1).Select(d => new SyncDay(Dec(d), true, false, null));

    private static IEnumerable<SyncDay> Lapsed(int from, int to) =>
        Enumerable.Range(from, to - from + 1).Select(d => new SyncDay(Dec(d), false, true, null));

    [Fact]
    public void NoRecord_IsNoStreakAtAll()
    {
        SyncStreakCalculator.Compute([], Today).Should().Be(SyncStreak.None);
    }

    [Fact]
    public void NightlySyncSince1Dec_CountsTwentyDays_AndNeverReset()
    {
        // Dec 1..20 inclusive: 20 days.
        var streak = SyncStreakCalculator.Compute(Synced(1, 20), Today);

        streak.Should().Be(new SyncStreak(20, 20, null, null, Dec(1)));
        streak.MeetsTarget.Should().BeTrue();
    }

    [Fact]
    public void FourteenthDay_IsTheFirstThatMeetsTheTarget()
    {
        SyncStreakCalculator.Compute(Synced(7, 20), Today).MeetsTarget.Should().BeTrue();   // Dec 7..20 = 14
        SyncStreakCalculator.Compute(Synced(8, 20), Today).MeetsTarget.Should().BeFalse();  // Dec 8..20 = 13
    }

    [Fact]
    public void TodayWithNoSuccessYet_IsStillOpen_NotAMiss()
    {
        // Dec 1..19 synced, nothing yet on the 20th: 19 days, not a reset.
        var streak = SyncStreakCalculator.Compute(Synced(1, 19), Today);

        streak.Should().Be(new SyncStreak(19, 19, null, null, Dec(1)));
    }

    [Fact]
    public void ManualReconnect_ResetsTheStreak_AndTheLongestRunIsKept()
    {
        // Binance: synced Dec 1..10 (10 days), key revoked on Dec 11 and the owner re-keyed it,
        // synced Dec 12..20 (9 days). Streak restarts the day after the owner acted.
        List<SyncDay> history = [.. Synced(1, 10), new SyncDay(Dec(11), false, false, "HTTP_401"), .. Synced(12, 20)];

        var streak = SyncStreakCalculator.Compute(history, Today);

        streak.Should().Be(new SyncStreak(9, 10, "owner_action:HTTP_401", Dec(11), Dec(1)));
    }

    [Fact]
    public void ManualDataFix_ResetsTheStreak_UnderItsOwnReason()
    {
        // VISION.md, Done measure 1: a manual data fix resets the count. Synced Dec 1..10 (10); on Dec 11 the owner
        // reopened an account the sync had retired and it synced again that day; synced Dec 12..20 (9).
        List<SyncDay> history = [.. Synced(1, 10), new SyncDay(Dec(11), true, false, "DATA_FIX"), .. Synced(12, 20)];

        var streak = SyncStreakCalculator.Compute(history, Today);

        streak.Should().Be(new SyncStreak(9, 10, "data_fix", Dec(11), Dec(1)));
    }

    [Fact]
    public void ManualDataFixWhileAwaitingReconsent_StillResetsTheStreak()
    {
        // Synced Dec 1..8 (8), warned lapse on Dec 9 (held), a data fix on Dec 10, synced Dec 11..20 (10). The fix is no
        // re-consent, so the held 8 days are lost.
        List<SyncDay> history =
            [.. Synced(1, 8), .. Lapsed(9, 9), new SyncDay(Dec(10), false, false, "DATA_FIX"), .. Synced(11, 20)];

        SyncStreakCalculator.Compute(history, Today).Should().Be(new SyncStreak(10, 10, "data_fix", Dec(10), Dec(1)));
    }

    [Fact]
    public void OwnerActionDay_EvenWithASuccessThatDay_IsNotCounted()
    {
        // The owner fixed it and the sync then succeeded on Dec 11: that day is the reset, Dec 12..20 count (9).
        List<SyncDay> history = [.. Synced(1, 10), new SyncDay(Dec(11), true, false, "HTTP_401"), .. Synced(12, 20)];

        SyncStreakCalculator.Compute(history, Today).CurrentDays.Should().Be(9);
    }

    [Fact]
    public void ReconsentWithWarning_DoesNotResetTheStreak()
    {
        // TrueLayer: synced Dec 1..8 (8), consent lapsed Dec 9..12 (4 excused days), one-tap re-consent,
        // synced Dec 13..20 (8). 8 + 8 = 16; the 4 lapsed days neither count nor reset.
        List<SyncDay> history = [.. Synced(1, 8), .. Lapsed(9, 12), .. Synced(13, 20)];

        var streak = SyncStreakCalculator.Compute(history, Today);

        streak.Should().Be(new SyncStreak(16, 16, null, null, Dec(1)));
    }

    [Fact]
    public void ParkedAccountRecordsNothingAfterTheLapse_TheStreakIsStillHeld()
    {
        // Synced Dec 1..8 (8); the lapse is recorded on Dec 9 only, the parked account is not synced on Dec 10..12;
        // re-consented and synced Dec 13..20 (8): 16.
        List<SyncDay> history = [.. Synced(1, 8), .. Lapsed(9, 9), .. Synced(13, 20)];

        SyncStreakCalculator.Compute(history, Today).Should().Be(new SyncStreak(16, 16, null, null, Dec(1)));
    }

    [Fact]
    public void LapseNeverReconsented_HoldsTheCount_ButDoesNotMeetTheTarget()
    {
        // Synced Dec 1..15 (15), lapsed on Dec 16, still waiting on the 20th.
        List<SyncDay> history = [.. Synced(1, 15), .. Lapsed(16, 16)];

        var streak = SyncStreakCalculator.Compute(history, Today);

        streak.Should().Be(new SyncStreak(15, 15, null, null, Dec(1), AwaitingReconsent: true));
        streak.MeetsTarget.Should().BeFalse();
    }

    [Fact]
    public void ParkedAfterALostKey_KeepsTheOwnerActionReason()
    {
        // Synced Dec 1..10, key revoked on Dec 11, nothing recorded since: the owner's next reconnect answers it.
        List<SyncDay> history = [.. Synced(1, 10), new SyncDay(Dec(11), false, false, "HTTP_401")];

        SyncStreakCalculator.Compute(history, Today)
            .Should().Be(new SyncStreak(0, 10, "owner_action:HTTP_401", Dec(11), Dec(1), AwaitingOwner: true));
    }

    [Fact]
    public void DayWithNoRecord_IsAMissedSync_ThatResetsTheStreak()
    {
        // Synced Dec 1..5 (5), nothing recorded Dec 6 and 7, synced Dec 8..20 (13).
        List<SyncDay> history = [.. Synced(1, 5), .. Synced(8, 20)];

        var streak = SyncStreakCalculator.Compute(history, Today);

        streak.Should().Be(new SyncStreak(13, 13, "missed_sync", Dec(7), Dec(1)));
    }

    [Fact]
    public void DayOfOnlyFailedAttempts_IsAMissedSync()
    {
        // Dec 5 had only transient failures (no success row): Dec 1..4 = 4, reset on the 5th, Dec 6..20 = 15.
        List<SyncDay> history = [.. Synced(1, 4), new SyncDay(Dec(5), false, false, null), .. Synced(6, 20)];

        SyncStreakCalculator.Compute(history, Today).Should().Be(new SyncStreak(15, 15, "missed_sync", Dec(5), Dec(1)));
    }

    [Fact]
    public void AccountConnectedOn15Dec_CountsOnlyFromItsFirstRecord()
    {
        // Dec 15..20 = 6 days; the days before it existed are not misses.
        SyncStreakCalculator.Compute(Synced(15, 20), Today).Should().Be(new SyncStreak(6, 6, null, null, Dec(15)));
    }

    [Fact]
    public void ManyRowsForOneDay_AreOneDay()
    {
        List<SyncDay> history = [.. Synced(18, 20), .. Synced(19, 20)];

        SyncStreakCalculator.Compute(history, Today).CurrentDays.Should().Be(3);
    }

    [Fact]
    public void StillAwaitingTheOwner_OnTheDayAsked_ReadsAsZero()
    {
        // Revoked Dec 18 and nobody has reconnected: Dec 18..20 each carry the failure.
        List<SyncDay> history = [.. Synced(1, 17), new SyncDay(Dec(18), false, false, "HTTP_401"),
            new SyncDay(Dec(19), false, false, "HTTP_401"), new SyncDay(Dec(20), false, false, "HTTP_401")];

        SyncStreakCalculator.Compute(history, Today)
            .Should().Be(new SyncStreak(0, 17, "owner_action:HTTP_401", Dec(20), Dec(1), AwaitingOwner: true));
    }
}
