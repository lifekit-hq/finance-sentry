namespace FinanceSentry.Tests.Unit.BankSync.Monobank;

using System.Net;
using FinanceSentry.Modules.BankSync.Infrastructure.Monobank;
using FluentAssertions;
using Xunit;

/// <summary>
/// A non-success Monobank response keeps its status, which EnsureSuccessStatusCode threw away, and tells a server
/// error apart. Its body stays out of the message (privacy defect): the message reaches the account's last error, logs
/// and the error tracker, and no scrub rule can tell a plain-text or HTML body apart from the rest of it.
/// </summary>
public class MonobankErrorBodyTests
{
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, """{"errorDescription":"Unknown error"}""", "MONOBANK_SERVER_ERROR")]
    [InlineData(HttpStatusCode.BadRequest, """{"errorDescription":"Unknown account"}""", "MONOBANK_HTTP_ERROR")]
    public async Task GetClientInfo_Failure_KeepsTheStatusAndLeavesTheBodyOut(
        HttpStatusCode status, string body, string expectedCode)
    {
        var client = new MonobankStubHttpHandler().Enqueue(status, body).BuildClient();

        var ex = (await client.Invoking(c => c.GetClientInfoAsync("token"))
            .Should().ThrowAsync<MonobankException>()).Which;

        ex.StatusCode.Should().Be((int)status);
        ex.ErrorCode.Should().Be(expectedCode);
        ex.Message.Should().Be($"Monobank API error ({(int)status}).");
    }
}
