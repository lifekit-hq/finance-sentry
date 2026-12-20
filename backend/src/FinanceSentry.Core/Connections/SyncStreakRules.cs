namespace FinanceSentry.Core.Connections;

/// <summary>The rules that decide which failures end a sync streak (Done measure 1: 14 days with no owner action).</summary>
public static class SyncStreakRules
{
    /// <summary>The days in a row every account must reach for Done measure 1.</summary>
    public const int TargetDays = 14;

    /// <summary>
    /// Failure codes of a required open-banking re-consent with a one-tap reconnect (TrueLayer's lost consent). The owner
    /// taps once and the sync resumes where it stopped, so these days neither count nor reset the streak.
    /// </summary>
    public static readonly IReadOnlySet<string> ReconsentCodes = new HashSet<string>(StringComparer.Ordinal)
    {
        "ITEM_LOGIN_REQUIRED",
    };

    /// <summary>Reset reason: a day with no successful sync and no excuse.</summary>
    public const string MissedSyncReason = "missed_sync";

    /// <summary>Prefix of the reset reason for a failure only the owner could fix, followed by the provider's code.</summary>
    public const string OwnerActionReasonPrefix = "owner_action:";

    /// <summary>Whether <paramref name="code"/> is a re-consent, not a failure that needs the owner's own fix.</summary>
    public static bool IsReconsent(string? code) => code is not null && ReconsentCodes.Contains(code);
}
