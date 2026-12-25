namespace FinanceSentry.Modules.BankSync.Application.Connections;

using FinanceSentry.Core.Connections;
using FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;

/// <summary>
/// Reads a failed Enable Banking call as a <see cref="ProviderFailure"/>. A session the bank closed or the consent's
/// end passing is a definitive credential loss; a bare 401/403/422 before the consent's end is only suspect.
/// </summary>
public sealed class EnableBankingFailureClassifier : IProviderFailureClassifier
{
    public const string ProviderName = "enablebanking";

    /// <summary>The code a lost consent is recorded with. It is TrueLayer's code too, so the sync streak reads a renewal as a re-consent.</summary>
    public const string ConsentLostCode = "ITEM_LOGIN_REQUIRED";

    public const string UnavailableCode = "ENABLEBANKING_UNAVAILABLE";

    private const int ServerErrorStatus = 500;
    private const int UnauthorizedStatus = 401;
    private const int ForbiddenStatus = 403;
    private const int NotFoundStatus = 404;
    private const int UnprocessableStatus = 422;
    private const int TooManyRequestsStatus = 429;

    public string Provider => ProviderName;

    public ProviderFailure Classify(Exception exception, ProviderFailureContext context) =>
        Classify(exception, context, consentExpiresAt: null);

    public ProviderFailure Classify(Exception exception, ProviderFailureContext context, DateTimeOffset? consentExpiresAt)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(context);

        if (exception is not EnableBankingException eb)
            return BankFailureShapes.ClassifyNonProvider(exception, UnavailableCode);

        if (eb.ErrorCode == "ENABLEBANKING_PARSE_ERROR")
            return ProviderFailure.Internal(eb.ErrorCode);
        if (eb.ErrorCode == "ENABLEBANKING_NOT_CONFIGURED")
            return ProviderFailure.Unknown(eb.ErrorCode);

        return eb.StatusCode switch
        {
            TooManyRequestsStatus => ProviderFailure.RateLimited(eb.ErrorCode, RetryAfterHint.NotBefore(context.At, eb.RetryAfter)),
            >= ServerErrorStatus => ProviderFailure.Transient(eb.ErrorCode),
            UnauthorizedStatus or ForbiddenStatus or UnprocessableStatus
                when consentExpiresAt is { } expiresAt && context.At >= expiresAt => ProviderFailure.CredentialDefinitive(ConsentLostCode),
            UnauthorizedStatus or ForbiddenStatus or UnprocessableStatus => ProviderFailure.CredentialSuspect(eb.ErrorCode),
            NotFoundStatus => ProviderFailure.ResourceGone(eb.ErrorCode),
            _ => ProviderFailure.Unknown(eb.ErrorCode),
        };
    }
}
