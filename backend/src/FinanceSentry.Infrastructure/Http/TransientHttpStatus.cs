namespace FinanceSentry.Infrastructure.Http;

using System.Net;
using Microsoft.Extensions.Http.Resilience;
using Polly;

/// <summary>
/// Classifies a provider's answer as transient (retryable: 5xx other than 501, 408, 429, a connection error) or not.
/// It is the one predicate the shared resilience pipeline retries on and its circuit breaker counts, and the one a
/// job's failure classification reads, so the two never disagree. It is the platform's own predicate except for 501
/// Not Implemented: a provider answers it for an endpoint it does not offer (TrueLayer's /cards for a bank without
/// cards), so asking again only repeats it. Permanent failures (400, 401, 403, 404, 422, 501, ...) are not transient.
/// </summary>
public static class TransientHttpStatus
{
    public static bool IsTransient(HttpStatusCode statusCode)
    {
        using var response = new HttpResponseMessage(statusCode);
        return IsTransient(Outcome.FromResult(response));
    }

    public static bool IsTransient(Outcome<HttpResponseMessage> outcome) =>
        HttpClientResiliencePredicates.IsTransient(outcome)
        && outcome.Result?.StatusCode != HttpStatusCode.NotImplemented;
}
