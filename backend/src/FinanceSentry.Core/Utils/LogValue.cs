namespace FinanceSentry.Core.Utils;

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

/// <summary>
/// The one rule for a value that came from a person or a remote caller, such as a ticker, a currency
/// code or a request path, reaching a log line: every control character (CR, LF, tab, ESC, the C1
/// range) and the Unicode line and paragraph separators are written as visible <c>\uXXXX</c> text, so
/// the value can never start a line of its own. A call site that logs such a value passes it through
/// <see cref="Escape(string?)"/>; the logging pipeline applies the same rule to every string property
/// (<c>LogValueEnricher</c>), which also covers values a call site cannot tell came from a person, such
/// as a ticker a job reads back from the database.
/// </summary>
public static partial class LogValue
{
    [GeneratedRegex(@"[\p{Cc}\p{Zl}\p{Zp}]")]
    private static partial Regex UnsafeCharacter();

    /// <summary>The value with each unsafe character written as <c>\uXXXX</c>; <c>null</c> stays <c>null</c>.</summary>
    // Every non-null path ends in Regex.Replace: CodeQL's cs/log-forging query reads that call as its
    // sanitizer, and a path returning the input itself (an early "nothing to escape" return) would carry
    // the user-provided taint past it.
    [return: NotNullIfNotNull(nameof(value))]
    public static string? Escape(string? value) =>
        value is null
            ? null
            : UnsafeCharacter().Replace(value, static match => $"\\u{(int)match.Value[0]:X4}");

    /// <summary>The date as <c>yyyy-MM-dd</c>, through the same rule.</summary>
    // A date holds no unsafe character. CodeQL does not count DateOnly among its safe types, so a date
    // parsed from a request is flagged at every log line; routing it through Escape closes that path.
    public static string Escape(DateOnly value) =>
        Escape(value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
}
