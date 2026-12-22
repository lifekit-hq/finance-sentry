namespace FinanceSentry.Modules.Alerts.Application.SyncFailures;

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FinanceSentry.Core.Connections;

/// <summary>
/// The words of a sync-failure issue. The issue can be public, so every value in it is either one of the app's own
/// constants, a number, a date, the internal row id, or a provider code that passed <see cref="SafeCode"/>.
/// The hidden markers are how a later run finds the issue (<see cref="SubjectMarker"/>) and knows it has already
/// written this moment (<see cref="OccurrenceMarker"/>).
/// </summary>
public static partial class SyncFailureIssueText
{
    public const string Label = "sync-failure";

    private const string Withheld = "withheld";

    // Counted across the whole code, not as a run: a card number written in groups has no long run.
    private const int MaxDigits = 6;

    public static string SubjectMarker(SyncFailureReport report) =>
        $"<!-- sync-failure:{report.Provider}:{report.Kind}:{report.SubjectId:D}:{report.FailureClass} -->";

    public static string OccurrenceMarker(SyncFailureReport report) =>
        $"<!-- sync-failure-occurrence:{report.State}:{report.FailingSince.ToUnixTimeMilliseconds()} -->";

    public static string Title(SyncFailureReport report) =>
        $"Sync failing: {report.Provider} {report.Kind} {report.SubjectId.ToString("N")[..8]} ({report.FailureClass})";

    public static string Body(SyncFailureReport report, SyncStreak streak) =>
        $"{SubjectMarker(report)}\n{OccurrenceMarker(report)}\nA sync keeps failing.\n\n{Facts(report, streak)}";

    public static string Comment(SyncFailureReport report, SyncStreak streak) =>
        $"{OccurrenceMarker(report)}\nThe same sync is failing.\n\n{Facts(report, streak)}";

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

    private static string Facts(SyncFailureReport report, SyncStreak streak)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"- Provider: `{report.Provider}`");
        text.AppendLine(CultureInfo.InvariantCulture, $"- Account kind: `{report.Kind}`");
        text.AppendLine(CultureInfo.InvariantCulture, $"- Record id: `{report.SubjectId:D}` (the app's row id, not an account number)");
        text.AppendLine(CultureInfo.InvariantCulture, $"- Error: {report.FailureClass}, code `{SafeCode(report.Code)}`");
        text.AppendLine(
            CultureInfo.InvariantCulture,
            $"- State: {report.State} after {report.ConsecutiveFailures} failures in a row, since {report.FailingSince.UtcDateTime:yyyy-MM-dd HH:mm} UTC");
        text.AppendLine(
            CultureInfo.InvariantCulture,
            $"- Sync streak: {streak.CurrentDays} days now, {streak.LongestDays} at longest, tracked since {Date(streak.TrackedSince)}");
        text.Append(
            CultureInfo.InvariantCulture,
            $"- Last streak reset: {Date(streak.LastResetOn)}, {SafeCode(streak.LastResetReason)}");
        return text.ToString();
    }

    private static string Date(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "never";

    [GeneratedRegex(@"^[A-Za-z0-9_.:\- ]{1,100}\z")]
    private static partial Regex CodeShape();

}
