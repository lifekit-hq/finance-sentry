namespace FinanceSentry.Infrastructure.ErrorReporting;

using System.Text.RegularExpressions;
using Sentry;

/// <summary>
/// Removes what an error report must never carry: amounts, account and card numbers, IBANs, tokens and
/// provider response bodies. Pattern-based, so it errs on the side of removing: a long number, a decimal
/// with a fraction or a JSON body is replaced whether or not it was money. It runs as the SDK's BeforeSend
/// and BeforeBreadcrumb, so every event and breadcrumb passes it whatever raised it.
/// Internal ids (a user, connection or account GUID) are kept: they name a row in this product's own database,
/// say nothing about the person or their money, and are what ties a report to the connection that failed.
/// </summary>
public static partial class ErrorScrubber
{
    public const string Removed = "[removed]";

    // Names whose values are removed whole, matched as a substring of a property or data key.
    private static readonly string[] SensitiveKeys =
    [
        "amount", "balance", "price", "quantity", "iban", "account", "card", "pan", "token", "secret", "password",
        "authorization", "apikey", "api_key", "cookie", "signature", "body", "response", "payload", "content",
        "credential", "bearer", "jwt", "pem", "bic", "sortcode",
    ];

    // A property that names an id or a count is kept even though it contains a sensitive word ("AccountId").
    private static readonly string[] SafeKeySuffixes = ["id", "count", "type", "kind", "status", "code", "name"];

    // Provider bodies reach a message as a JSON object or array, or as text after a marker such as "body:".
    // Both go to the end of the string: a body is the last thing a message carries.
    // Serilog renders a string value in quotes and escapes the quotes inside it, so a body that arrives as a
    // property ({Error} given an exception's message) reads {\"error\":...}: backslashes may precede the quote.
    [GeneratedRegex(@"(?:\{|\[)\s*\\*""[\s\S]*$|(?:response body|responsebody|body|content|payload|response)\s*[:=]\s*\S[\s\S]*$", RegexOptions.IgnoreCase)]
    private static partial Regex Body();

    [GeneratedRegex(@"\b[A-Z]{2}\d{2}(?:[ ]?[A-Z0-9]){11,30}\b")]
    private static partial Regex Iban();

    [GeneratedRegex(@"eyJ[\w-]+\.[\w-]+\.[\w-]*")]
    private static partial Regex Jwt();

    [GeneratedRegex(@"(?i)\bbearer\s+\S+|\b(?:token|secret|password|passwd|pwd|api[_-]?key|apikey|authorization|client_secret|access_token|refresh_token|code|key|signature)\s*[=:]\s*(?:bearer\s+)?\S+")]
    private static partial Regex KeyedSecret();

    [GeneratedRegex(@"[A-Za-z0-9_\-+/=]{32,}")]
    private static partial Regex LongOpaque();

    [GeneratedRegex(@"\b\d{2}-\d{2}-\d{2}\b")]
    private static partial Regex SortCode();

    [GeneratedRegex(@"(?<![\w.])\d(?:[ \-]?\d){7,}(?![\w])")]
    private static partial Regex LongNumber();

    [GeneratedRegex(@"[€$£¥]\s?\d[\d.,' ]*|\d[\d.,' ]*\s?(?:€|\$|£|¥|\b(?:EUR|USD|GBP|CHF|PLN|UAH|BTC|ETH|USDT|USDC)\b)", RegexOptions.IgnoreCase)]
    private static partial Regex CurrencyAmount();

    [GeneratedRegex(@"(?<![\d.\w])\d[\d,']*[.,]\d{2,8}(?![\d.\w])")]
    private static partial Regex Decimal();

    /// <summary>The scrubbed text of <paramref name="text"/>; null and empty pass through.</summary>
    public static string? Scrub(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        text = Body().Replace(text, Removed);
        text = Jwt().Replace(text, Removed);
        text = KeyedSecret().Replace(text, Removed);
        text = Iban().Replace(text, Removed);
        text = CurrencyAmount().Replace(text, Removed);
        text = SortCode().Replace(text, Removed);
        text = LongNumber().Replace(text, Removed);
        text = Decimal().Replace(text, Removed);
        return LongOpaque().Replace(text, match => Guid.TryParse(match.Value, out _) ? match.Value : Removed);
    }

    /// <summary>True when the value under <paramref name="key"/> must be removed whole.</summary>
    public static bool IsSensitiveKey(string key)
    {
        var lower = key.ToLowerInvariant();
        if (SafeKeySuffixes.Any(suffix => lower.EndsWith(suffix, StringComparison.Ordinal)))
            return false;
        return SensitiveKeys.Any(word => lower.Contains(word, StringComparison.Ordinal));
    }

    /// <summary>The SDK's BeforeSend: scrubs the event in place and sends it.</summary>
    public static SentryEvent Scrub(SentryEvent evt)
    {
        if (evt.Message is { } message)
        {
            message.Message = Scrub(message.Message);
            message.Formatted = Scrub(message.Formatted);
            // Parameters are the raw values the template was filled with.
            message.Params = null;
        }

        foreach (var exception in evt.SentryExceptions ?? [])
            exception.Value = Scrub(exception.Value);

        foreach (var (key, value) in evt.Extra.ToArray())
            evt.SetExtra(key, ScrubValue(key, value));

        foreach (var (key, value) in evt.Tags.ToArray())
            evt.SetTag(key, IsSensitiveKey(key) ? Removed : Scrub(value) ?? string.Empty);

        if (evt.Request is { } request)
        {
            // The query string and body can carry anything the caller sent.
            request.QueryString = null;
            request.Data = null;
            request.Cookies = null;
            // Headers carry credentials; the environment block carries the caller's address.
            request.Headers.Clear();
            request.Env.Clear();
            request.Url = request.Url is { } url ? Scrub(StripQuery(url)) : null;
        }

        return evt;
    }

    /// <summary>The SDK's BeforeBreadcrumb: the same rules for a breadcrumb's message and data.</summary>
    public static Breadcrumb? Scrub(Breadcrumb breadcrumb)
    {
        var data = breadcrumb.Data?.ToDictionary(
            pair => pair.Key,
            pair => IsSensitiveKey(pair.Key) ? Removed : Scrub(pair.Value) ?? string.Empty);
        return new Breadcrumb(Scrub(breadcrumb.Message) ?? string.Empty, breadcrumb.Type ?? "default", data, breadcrumb.Category, breadcrumb.Level);
    }

    private static object? ScrubValue(string key, object? value) => value switch
    {
        null => null,
        _ when IsSensitiveKey(key) => Removed,
        string text => Scrub(text),
        // A structure or collection is flattened to its scrubbed text: nothing inside it is trusted.
        _ when value.GetType().IsPrimitive || value is Guid or DateTime or DateTimeOffset or Enum => value,
        _ => Scrub(value.ToString()),
    };

    private static string StripQuery(string url)
    {
        var query = url.IndexOf('?', StringComparison.Ordinal);
        return query < 0 ? url : url[..query];
    }
}
