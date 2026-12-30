namespace FinanceSentry.Tests.Unit.BankSync.EnableBanking;

using System.Net;
using FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;
using FinanceSentry.Tests.Unit.BankSync.Monobank;
using FluentAssertions;
using Xunit;

/// <summary>
/// Intent (privacy defect): Enable Banking's error body never enters the exception message, which reaches logs, sync
/// job rows and the error tracker, since no scrub rule can tell a plain-text or HTML body apart from the rest of a
/// message. Only the body's error code is kept, as the exception's code.
/// </summary>
public class EnableBankingErrorBodyTests
{
    [Theory]
    // Enable Banking's documented error answer.
    [InlineData(
        HttpStatusCode.UnprocessableEntity,
        """{"message":"Required PSU header is not provided","code":422,"error":"ACCESS_DENIED","detail":"PSU header psuIpAddress is not provided"}""",
        "ENABLEBANKING_ACCESS_DENIED")]
    // A plain-text answer, the shape of the IBKR body that reached the error tracker.
    [InlineData(HttpStatusCode.ServiceUnavailable, "Error 500 - Server Error", "ENABLEBANKING_HTTP_503")]
    public async Task Failure_KeepsOnlyTheStatusAndRouteInTheMessage(HttpStatusCode status, string body, string expectedCode)
    {
        var client = EnableBankingFixtures.Client(new MonobankStubHttpHandler().Enqueue(status, body));

        var ex = (await client.Invoking(c => c.GetBalancesAsync("uid-card-1"))
            .Should().ThrowAsync<EnableBankingException>()).Which;

        ex.Message.Should().Be($"Enable Banking answered {(int)status} on GET /accounts/{{uid}}/balances.");
        ex.ErrorCode.Should().Be(expectedCode);
        ex.StatusCode.Should().Be((int)status);
    }
}
