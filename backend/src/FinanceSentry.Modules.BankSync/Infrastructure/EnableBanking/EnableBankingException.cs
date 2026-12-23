namespace FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;

using FinanceSentry.Core.Exceptions;

public class EnableBankingException(string errorCode, string message, int httpStatus = 500)
    : ApiException(httpStatus, errorCode, message)
{
    /// <summary>The wait Enable Banking's <c>Retry-After</c> asked for on a rate limit that named one.</summary>
    public TimeSpan? RetryAfter { get; init; }
}
