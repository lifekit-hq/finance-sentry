namespace FinanceSentry.Modules.BankSync.Infrastructure.TrueLayer;

using FinanceSentry.Core.Exceptions;

/// <summary>
/// A failed TrueLayer call. TrueLayer's error body never enters the message, which reaches logs, sync job rows and the
/// error tracker: the body can be plain text or an HTML page, which no scrub rule can tell apart from the rest of a
/// message. What the body said about the consent is read into the flags below where the body was read.
/// </summary>
public class TrueLayerException(string errorCode, string message, int httpStatus = 500)
    : ApiException(httpStatus, errorCode, message)
{
    /// <summary>
    /// The wait TrueLayer's <c>Retry-After</c> asked for, when the failure was a rate limit that named one. Kept apart
    /// from <see cref="ApiException.RetryAfterSeconds"/>, which would also put a header on the API's own response.
    /// </summary>
    public TimeSpan? RetryAfter { get; init; }

    /// <summary>The body named <c>invalid_grant</c>: TrueLayer rejected the refresh token, so the consent is gone.</summary>
    public bool RefreshRejected { get; init; }

    /// <summary>The body said the consent has expired or has been revoked.</summary>
    public bool ConsentEnded { get; init; }

    /// <summary>The body named <c>access_denied</c>.</summary>
    public bool AccessDenied { get; init; }

    /// <summary>A rejected refresh or an ended consent: only a reconnect with the person present restores access.</summary>
    public bool ConsentLost => RefreshRejected || ConsentEnded;
}
