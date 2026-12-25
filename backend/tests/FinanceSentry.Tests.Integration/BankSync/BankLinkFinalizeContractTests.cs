namespace FinanceSentry.Tests.Integration.BankSync;

using System.Net;
using System.Net.Http.Json;
using FinanceSentry.Modules.BankSync.Application.Commands;
using FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;
using FinanceSentry.Modules.BankSync.Infrastructure.TrueLayer;
using FluentAssertions;
using Moq;
using Xunit;

/// <summary>
/// REST contract for the bank-link finalize calls the app makes once a bank's callback hands it the code and state:
///   POST /api/v1/accounts/truelayer/finalize
///   POST /api/v1/accounts/enablebanking/finalize
/// Body <c>{code, state}</c>; 200 <c>{accountsConnected}</c>; 401 signed out; 400 when the body lacks a code or state (an
/// empty one is refused by the command validators, which the mocked handlers here replace); a refusal keeps the
/// provider's status and error code. The command carries the person the access token names.
/// </summary>
public class BankLinkFinalizeContractTests(BankSyncApiFactory factory) : IClassFixture<BankSyncApiFactory>
{
    private const string Code = "bank-code";
    private const string State = "0f8fad5bd9cb469fa16570867728950e";

    private readonly HttpClient _client = factory.CreateAuthenticatedClient();
    private readonly BankSyncApiFactory _factory = factory;

    [Theory]
    [InlineData("truelayer")]
    [InlineData("enablebanking")]
    public async Task Finalize_SignedOut_Returns401(string provider)
    {
        var response = await _factory.CreateClient().PostAsJsonAsync($"/api/v1/accounts/{provider}/finalize", new { code = Code, state = State });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("truelayer", "{\"state\":\"s\"}")]
    [InlineData("enablebanking", "{\"code\":\"c\"}")]
    public async Task Finalize_WithoutCodeOrState_Returns400(string provider, string body)
    {
        var response = await _client.PostAsync(
            $"/api/v1/accounts/{provider}/finalize", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task FinalizeEnableBanking_Returns200WithTheAccountsConnected_ForTheSignedInPerson()
    {
        _factory.FinalizeEnableBankingMock
            .Setup(h => h.Handle(It.IsAny<FinalizeEnableBankingConnectCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FinalizeEnableBankingConnectResult(_factory.TestUserId, 1, [Guid.NewGuid()]));

        // The class shares one handler mock: a state of its own keeps another test's call out of this count.
        var state = Guid.NewGuid().ToString("N");

        var response = await _client.PostAsJsonAsync("/api/v1/accounts/enablebanking/finalize", new { code = Code, state });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<FinalizeShape>())!.AccountsConnected.Should().Be(1);
        _factory.FinalizeEnableBankingMock.Verify(h => h.Handle(
            It.Is<FinalizeEnableBankingConnectCommand>(c => c.UserId == _factory.TestUserId && c.Reference == state && c.Code == Code),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task FinalizeTrueLayer_Returns200WithTheAccountsConnected_ForTheSignedInPerson()
    {
        _factory.FinalizeTrueLayerMock
            .Setup(h => h.Handle(It.IsAny<FinalizeTrueLayerConnectCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FinalizeTrueLayerConnectResult(_factory.TestUserId, 2, [Guid.NewGuid(), Guid.NewGuid()]));

        // The class shares one handler mock: a state of its own keeps another test's call out of this count.
        var state = Guid.NewGuid().ToString("N");

        var response = await _client.PostAsJsonAsync("/api/v1/accounts/truelayer/finalize", new { code = Code, state });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<FinalizeShape>())!.AccountsConnected.Should().Be(2);
        _factory.FinalizeTrueLayerMock.Verify(h => h.Handle(
            It.Is<FinalizeTrueLayerConnectCommand>(c => c.UserId == _factory.TestUserId && c.Reference == state && c.Code == Code),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task FinalizeEnableBanking_AConsentThePersonDidNotStart_Returns404WithItsCode()
    {
        _factory.FinalizeEnableBankingMock
            .Setup(h => h.Handle(It.IsAny<FinalizeEnableBankingConnectCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EnableBankingException("ENABLEBANKING_CONNECTION_NOT_FOUND", "No Enable Banking consent you started matches this approval.", 404));

        var response = await _client.PostAsJsonAsync("/api/v1/accounts/enablebanking/finalize", new { code = Code, state = State });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadFromJsonAsync<ErrorShape>())!.ErrorCode.Should().Be("ENABLEBANKING_CONNECTION_NOT_FOUND");
    }

    [Fact]
    public async Task FinalizeTrueLayer_AFlowThePersonDidNotStart_Returns404WithItsCode()
    {
        _factory.FinalizeTrueLayerMock
            .Setup(h => h.Handle(It.IsAny<FinalizeTrueLayerConnectCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TrueLayerException("TRUELAYER_CONNECTION_NOT_FOUND", "No TrueLayer connect flow you started matches this approval.", 404));

        var response = await _client.PostAsJsonAsync("/api/v1/accounts/truelayer/finalize", new { code = Code, state = State });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadFromJsonAsync<ErrorShape>())!.ErrorCode.Should().Be("TRUELAYER_CONNECTION_NOT_FOUND");
    }

    private sealed record FinalizeShape(int AccountsConnected);

    private sealed record ErrorShape(string Error, string ErrorCode);
}
