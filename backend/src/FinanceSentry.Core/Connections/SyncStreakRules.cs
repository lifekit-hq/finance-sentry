namespace FinanceSentry.Core.Connections;

/// <summary>The rules that decide which failures end a sync streak (Done measure 1: 14 days with no owner action).</summary>
public static class SyncStreakRules
{
    /// <summary>The days in a row every account must reach for Done measure 1.</summary>
    public const int TargetDays = 14;

    /// <summary>
    /// Failure codes of a lost open-banking consent (TrueLayer's). When the owner was warned it was expiring, it is the
    /// periodic re-consent with a one-tap reconnect (VISION.md): those days neither count nor reset the streak. An
    /// unwarned loss is owner action like any other.
    /// </summary>
    public static readonly IReadOnlySet<string> ReconsentCodes = new HashSet<string>(StringComparer.Ordinal)
    {
        "ITEM_LOGIN_REQUIRED",
    };

    /// <summary>How long before the lapse the expiry warning may have been raised and still count as this lapse's.</summary>
    public const int ReconsentWarningDays = 14;

    /// <summary>Reset reason: a day with no successful sync and no excuse.</summary>
    public const string MissedSyncReason = "missed_sync";

    /// <summary>Prefix of the reset reason for a failure only the owner could fix, followed by the provider's code.</summary>
    public const string OwnerActionReasonPrefix = "owner_action:";

    /// <summary>
    /// The owner-action code a manual data fix is stored under: a person changed the subject's synced data by hand (the
    /// owner reopening an account the sync retired, an operator's repair), so the days before it were not unattended.
    /// No provider reports this code.
    /// </summary>
    public const string DataFixCode = "DATA_FIX";

    /// <summary>Reset reason: a manual data fix (<see cref="DataFixCode"/>).</summary>
    public const string DataFixReason = "data_fix";

    /// <summary>
    /// The owner-action code a reconnect the owner made is stored under (new credentials or a new consent on a connection
    /// that keeps its rows), when no failure had already ended the streak and it renews no consent the owner was warned
    /// about (<see cref="ReconsentWarningDays"/>). No provider reports this code; its reset reason is
    /// <see cref="OwnerActionReasonPrefix"/> followed by it.
    /// </summary>
    public const string ReconnectCode = "RECONNECT";

    /// <summary>Whether <paramref name="code"/> is a re-consent, not a failure that needs the owner's own fix.</summary>
    public static bool IsReconsent(string? code) => code is not null && ReconsentCodes.Contains(code);

    /// <summary>The reset reason an owner-action day records.</summary>
    public static string OwnerActionReason(string code) =>
        code == DataFixCode ? DataFixReason : OwnerActionReasonPrefix + code;
}
