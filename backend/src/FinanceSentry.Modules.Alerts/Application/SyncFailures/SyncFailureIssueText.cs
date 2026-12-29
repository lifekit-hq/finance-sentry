namespace FinanceSentry.Modules.Alerts.Application.SyncFailures;

using System.Globalization;
using System.Text.RegularExpressions;
using FinanceSentry.Core.Connections;
using FinanceSentry.Modules.Alerts.Domain.Ports;

/// <summary>
/// The tracker event of a sync failure. The tracker is shared, so every value in it is either one of the app's own
/// constants, a number, the internal row id, or a provider code that passed <see cref="SafeCode"/>. No date is written:
/// the tracker stamps each event itself, and the error scrubber removes anything shaped like a long number.
/// </summary>
public static partial class SyncFailureIssueText
{
    private const string Withheld = "withheld";

    // Counted across the whole code, not as a run: a card number written in groups has no long run.
    private const int MaxDigits = 6;

    /// <summary>One issue per account and failure class, as the earlier public issues were.</summary>
    public static string Fingerprint(SyncFailureReport report) =>
        $"sync-failure:{report.Provider}:{report.Kind}:{report.SubjectId:D}:{report.FailureClass}";

    public static string Title(SyncFailureReport report) =>
        $"Sync failing: {report.Provider} {report.Kind} {report.SubjectId.ToString("N")[..8]} ({report.FailureClass})";

    public static TrackerEvent Event(SyncFailureReport report, SyncStreak streak) => new(
        Fingerprint(report),
        Title(report),
        new Dictionary<string, string>
        {
            ["provider"] = report.Provider,
            ["account_kind"] = report.Kind,
            ["error_class"] = report.FailureClass.ToString(),
            ["error_code"] = SafeCode(report.Code),
            ["health_state"] = report.State.ToString(),
        },
        new Dictionary<string, string>
        {
            ["consecutive_failures"] = report.ConsecutiveFailures.ToString(CultureInfo.InvariantCulture),
            ["streak_current_days"] = streak.CurrentDays.ToString(CultureInfo.InvariantCulture),
            ["streak_longest_days"] = streak.LongestDays.ToString(CultureInfo.InvariantCulture),
            ["streak_last_reset_reason"] = SafeCode(streak.LastResetReason),
        });

    /// <summary>
    /// A code as it may be published: a short identifier of letters, digits and <c>_.:-</c> and spaces with fewer than six digits
    /// in all, which an account number, card number or IBAN would not pass. It is a guard against numbers, not against text:
    /// the provider classifiers only emit constants, status codes and exception type names, and a secret that happened to
    /// look like one of those would pass. Anything that fails is withheld rather than cleaned up.
    /// </summary>
    public static string SafeCode(string? code) => code switch
    {
        null or "" => "none",
        _ when CodeShape().IsMatch(code) && code.Count(char.IsAsciiDigit) < MaxDigits => code,
        _ => Withheld,
    };

    [GeneratedRegex(@"^[A-Za-z0-9_.:\- ]{1,100}\z")]
    private static partial Regex CodeShape();

}
