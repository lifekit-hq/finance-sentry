using System.Net;
using FinanceSentry.Modules.CryptoSync.Domain.Exceptions;
using FinanceSentry.Modules.CryptoSync.Infrastructure.RevolutX;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FinanceSentry.Tests.Unit.CryptoSync.RevolutX;

/// <summary>
/// Intent (privacy defect): Revolut X's error text never enters the exception, neither its message nor the HTTP
/// exception inside it. Both reach logs, the credential's last sync error and the error tracker, and no scrub rule can
/// tell a plain-text or HTML body apart from the rest of a message. Revolut X sends no error code, so the status is all
/// that is kept.
/// </summary>
public class RevolutXErrorBodyTests
{
    private readonly StubHttpMessageHandler _handler = new();

    private RevolutXHttpClient CreateClient() =>
        new(
            new HttpClient(_handler),
            Options.Create(new RevolutXOptions()),
            new FixedTimeProvider(DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(RevolutXTestKeys.OpenSslBalancesTimestamp))));

    // A gateway's HTML page in front of the API.
    private const string GatewayPage =
        "<html><head><title>502 Bad Gateway</title></head><body><center><h1>502 Bad Gateway</h1></center></body></html>";

    public static TheoryData<HttpStatusCode, string, string, string> Answers => new()
    {
        // Revolut X's refusal of a key restricted to other IP addresses.
        { HttpStatusCode.Unauthorized, RevolutXFixtures.Unauthorized, "Revolut X API error: HTTP 401.", "HTTP 401" },
        { HttpStatusCode.BadGateway, GatewayPage, "Revolut X API error: HTTP 502.", "HTTP 502" },
    };

    [Theory]
    [MemberData(nameof(Answers))]
    public async Task AFailedCall_KeepsOnlyTheStatus(
        HttpStatusCode status, string body, string expectedMessage, string expectedInnerMessage)
    {
        _handler.Respond("/api/1.0/balances", body, status);
        var credentials = RevolutXSigner.ParseCredentials(new string('k', 64), RevolutXTestKeys.Ed25519PrivateKeyPem);

        var ex = (await CreateClient().Invoking(c => c.GetBalancesAsync(credentials))
            .Should().ThrowAsync<RevolutXException>()).Which;

        ex.Message.Should().Be(expectedMessage);
        ex.InnerException.Should().BeOfType<HttpRequestException>()
            .Which.Message.Should().Be(expectedInnerMessage);
        ex.VenueStatusCode.Should().Be((int)status);
    }
}
