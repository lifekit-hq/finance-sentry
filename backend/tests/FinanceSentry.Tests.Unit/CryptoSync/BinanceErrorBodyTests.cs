using System.Net;
using FinanceSentry.Modules.CryptoSync.Domain.Exceptions;
using FinanceSentry.Modules.CryptoSync.Domain.Interfaces;
using FinanceSentry.Modules.CryptoSync.Infrastructure.Binance;
using FinanceSentry.Tests.Unit.CryptoSync.RevolutX;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FinanceSentry.Tests.Unit.CryptoSync;

/// <summary>
/// Intent (privacy defect): Binance's error text never enters the exception message, which reaches logs, the
/// credential's last sync error and the error tracker. Its -2015 msg names the IP address the request came from, and
/// no scrub rule can tell a plain-text or HTML body apart from the rest of a message. The status and Binance's code
/// are kept.
/// </summary>
public class BinanceErrorBodyTests
{
    private const string ApiKey = "testapikeytestapikeytestapikeytestapikeytestapikey123456";
    private const string ApiSecret = "testsecrettestsecrettestsecrettestsecrettestsecret123456";

    private readonly StubHttpMessageHandler _handler = new();

    private BinanceHttpClient CreateClient() => new(new HttpClient(_handler), Options.Create(new BinanceOptions()));

    [Theory]
    // Binance's answer to a key refused for its IP, which names the address it saw ("request ip"); the address here
    // is a documentation one.
    [InlineData(
        HttpStatusCode.Unauthorized,
        """{"code":-2015,"msg":"Invalid API-key, IP, or permissions for action, request ip: 203.0.113.7"}""",
        "Binance API error: HTTP 401, code -2015.",
        -2015)]
    // A gateway's HTML page in front of the API, which carries no Binance code.
    [InlineData(
        HttpStatusCode.BadGateway,
        "<html><head><title>502 Bad Gateway</title></head><body><center><h1>502 Bad Gateway</h1></center></body></html>",
        "Binance API error: HTTP 502.",
        null)]
    public async Task AFailedCall_KeepsOnlyTheStatusAndCodeInTheMessage(
        HttpStatusCode status, string body, string expectedMessage, int? expectedCode)
    {
        _handler.Respond("/api/v3/account", body, status);

        var ex = (await CreateClient().Invoking(c => c.GetAccountAsync(ApiKey, ApiSecret))
            .Should().ThrowAsync<BinanceException>()).Which;

        ex.Message.Should().Be(expectedMessage);
        ex.BinanceErrorCode.Should().Be(expectedCode);
        ex.VenueStatusCode.Should().Be((int)status);
    }

    [Fact]
    public async Task ARefusedFiatHistory_KeepsOnlyItsCodeInTheMessage()
    {
        _handler.Respond(
            "/sapi/v1/fiat/orders",
            """{"code": "100001", "message": "refused", "data": [], "total": 0, "success": false}""");
        var options = Options.Create(new BinanceOptions());
        var adapter = new BinanceAdapter(
            CreateClient(), new BinanceHoldingsAggregator(), NullLogger<BinanceAdapter>.Instance, options);
        var from = new DateTime(2027, 4, 9, 0, 0, 0, DateTimeKind.Utc);

        var ex = (await adapter.Invoking(a => a.GetFlowsAsync(ApiKey, ApiSecret, new CryptoFlowWalk(from, from.AddDays(11))))
            .Should().ThrowAsync<BinanceException>()).Which;

        ex.Message.Should().Be("Binance fiat history refused with code 100001.");
    }
}
