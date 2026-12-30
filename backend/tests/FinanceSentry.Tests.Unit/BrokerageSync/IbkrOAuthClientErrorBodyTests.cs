using System.Net;
using System.Security.Cryptography;
using FinanceSentry.Modules.BrokerageSync.Domain.Exceptions;
using FinanceSentry.Modules.BrokerageSync.Infrastructure.IBKR.OAuth;
using FinanceSentry.Tests.Unit.BankSync.Monobank;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FinanceSentry.Tests.Unit.BrokerageSync;

/// <summary>
/// Intent (privacy defect): IBKR's error body never enters the exception message, which reaches logs, the
/// credential's last error and the error tracker. IBKR's plain-text 503 body reached the tracker whole, because no
/// scrub rule can tell plain text apart from the rest of a message. "Backend down", the one thing read from a body,
/// travels as a flag instead.
/// </summary>
public class IbkrOAuthClientErrorBodyTests
{
    [Theory]
    // The live-session-token answer the error tracker received whole.
    [InlineData(HttpStatusCode.ServiceUnavailable, "Error 500 - Server Error", false)]
    // IBKR's answer to the token request during an outage.
    [InlineData(HttpStatusCode.Unauthorized, """{"error":"backend down","statusCode":401}""", true)]
    public async Task LiveSessionTokenFailure_KeepsOnlyTheStatusInTheMessage(
        HttpStatusCode status, string body, bool backendDown)
    {
        var handler = new MonobankStubHttpHandler().Enqueue(status, body);
        var client = new IbkrOAuthClient(
            new HttpClient(handler), Options.Create(new IbkrOAuthOptions()), NullLogger<IbkrOAuthClient>.Instance);
        using var credentials = Credentials();

        var ex = (await client.Invoking(c => c.GetAccountsAsync(credentials))
            .Should().ThrowAsync<BrokerAuthException>()).Which;

        handler.RequestPaths.Should().Equal("/v1/api/oauth/live_session_token");
        ex.Message.Should().Be($"IBKR live-session-token request failed ({(int)status}).");
        ex.UpstreamStatusCode.Should().Be(status);
        ex.UpstreamBackendDown.Should().Be(backendDown);
    }

    private static IbkrOAuthCredentials Credentials()
    {
        var encryptionKey = RSA.Create(2048);
        var (prime, generator) = IbkrOAuthSigner.ParseDhParams(IbkrOAuthSignerTests.DhParamPem);
        return new IbkrOAuthCredentials
        {
            UserId = Guid.NewGuid(),
            ConsumerKey = "TESTCONS",
            AccessToken = "access-token",
            AccessTokenSecret = Convert.ToBase64String(
                encryptionKey.Encrypt("access-token-secret"u8.ToArray(), RSAEncryptionPadding.Pkcs1)),
            SignatureKey = RSA.Create(2048),
            EncryptionKey = encryptionKey,
            DhPrime = prime,
            DhGenerator = generator,
        };
    }
}
