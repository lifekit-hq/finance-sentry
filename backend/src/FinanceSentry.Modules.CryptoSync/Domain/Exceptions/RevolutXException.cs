using System.Net;

namespace FinanceSentry.Modules.CryptoSync.Domain.Exceptions;

/// <summary>
/// Revolut X API and credential failures (422 / INVALID_CREDENTIALS). An HTTP failure carries an
/// <see cref="HttpRequestException"/> with the status code as its inner exception, so the job
/// failure classifier can tell a throttled or 5xx run (transient) from a rejected key (sticky).
/// </summary>
public sealed class RevolutXException : CryptoExchangeException
{
    /// <summary>The HTTP status Revolut X answered with, when the failure was an HTTP response.</summary>
    public int? VenueStatusCode { get; }

    /// <summary>The stored key pair cannot be used (missing, or not an Ed25519 PKCS#8 PEM): only the user can fix it.</summary>
    public bool IsUnreadableKey { get; private init; }

    public RevolutXException(string message)
        : base(message)
    {
    }

    public RevolutXException(string message, Exception innerException)
        : base(message, innerException)
    {
        VenueStatusCode = innerException is HttpRequestException { StatusCode: { } status } ? (int)status : null;
    }

    /// <summary>
    /// A non-success answer, by its status alone: Revolut X sends no error code. Its message stays out of this
    /// exception and the inner one alike, as both reach logs, the credential's last sync error and the error tracker,
    /// and no scrub rule can tell a venue's plain-text or HTML body apart from the rest of a message.
    /// </summary>
    public static RevolutXException ApiError(HttpStatusCode status) =>
        new($"Revolut X API error: HTTP {(int)status}.", new HttpRequestException($"HTTP {(int)status}", inner: null, status));

    public static RevolutXException UnreadableKey(string message) => new(message) { IsUnreadableKey = true };
}
