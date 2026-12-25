namespace FinanceSentry.Tests.Unit.BankSync.API;

using System.Security.Claims;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.BankSync.API.Controllers;
using FinanceSentry.Modules.BankSync.API.Responses;
using FinanceSentry.Modules.BankSync.Application.Commands;
using FinanceSentry.Modules.BankSync.Application.Queries;
using FinanceSentry.Modules.BankSync.Application.Services;
using FinanceSentry.Modules.BankSync.Domain.Repositories;
using FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;
using FinanceSentry.Modules.BankSync.Infrastructure.TrueLayer;
using FluentAssertions;
using Hangfire;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

/// <summary>
/// Intent (the owner's Revolut card link on an iPhone, started in the home-screen app): the bank returned the approval
/// to Safari, which had no state cookie from the home-screen app, so the link was refused. A bank's callback now hands its
/// code and state to the app on Accounts, and the signed-in app finalizes through an authenticated call that carries the
/// person, so the link finishes in whichever signed-in browser the bank returns to.
/// </summary>
public class BankCallbackHandBackTests
{
    private static readonly Guid OwnerId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private const string State = "0f8fad5bd9cb469fa16570867728950e";
    private const string Code = "auth-code";
    private const string Accounts = "http://localhost:4200/accounts/list";

    private readonly Mock<ICommandHandler<BeginTrueLayerConnectCommand, BeginTrueLayerConnectResult>> _beginTrueLayer = new();
    private readonly Mock<ICommandHandler<FinalizeTrueLayerConnectCommand, FinalizeTrueLayerConnectResult>> _finalizeTrueLayer = new();
    private readonly Mock<ICommandHandler<BeginEnableBankingConnectCommand, BeginEnableBankingConnectResult>> _beginEnableBanking = new();
    private readonly Mock<ICommandHandler<FinalizeEnableBankingConnectCommand, FinalizeEnableBankingConnectResult>> _finalizeEnableBanking = new();

    public BankCallbackHandBackTests()
    {
        _beginTrueLayer
            .Setup(h => h.Handle(It.IsAny<BeginTrueLayerConnectCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BeginTrueLayerConnectResult("https://auth.truelayer.com/?state=" + State, State));
        _beginEnableBanking
            .Setup(h => h.Handle(It.IsAny<BeginEnableBankingConnectCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BeginEnableBankingConnectResult("https://tilisy.enablebanking.com/welcome", State));
        _finalizeTrueLayer
            .Setup(h => h.Handle(It.IsAny<FinalizeTrueLayerConnectCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FinalizeTrueLayerConnectResult(OwnerId, 2, [Guid.NewGuid(), Guid.NewGuid()]));
        _finalizeEnableBanking
            .Setup(h => h.Handle(It.IsAny<FinalizeEnableBankingConnectCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FinalizeEnableBankingConnectResult(OwnerId, 1, [Guid.NewGuid()]));
    }

    [Fact]
    public void TrueLayerCallback_HandsTheCodeAndStateToAccountsAndFinalizesNothing()
    {
        var result = CreateController().TrueLayerCallback(Code, State, error: null);

        result.Should().BeOfType<RedirectResult>().Which.Url.Should()
            .Be($"{Accounts}?finishConnect=truelayer&code={Code}&state={State}");
        _finalizeTrueLayer.VerifyNoOtherCalls();
    }

    [Fact]
    public void EnableBankingCallback_HandsTheCodeAndStateToAccountsAndFinalizesNothing()
    {
        var result = CreateController().EnableBankingCallback(Code, State, error: null);

        result.Should().BeOfType<RedirectResult>().Which.Url.Should()
            .Be($"{Accounts}?finishConnect=enablebanking&code={Code}&state={State}");
        _finalizeEnableBanking.VerifyNoOtherCalls();
    }

    [Fact]
    public void Callback_EscapesTheBanksValuesSoNoneAddsAQueryParameter()
    {
        var result = CreateController().EnableBankingCallback("a&b=c", "s t", error: null);

        result.Should().BeOfType<RedirectResult>().Which.Url.Should()
            .Be($"{Accounts}?finishConnect=enablebanking&code=a%26b%3Dc&state=s%20t");
    }

    [Theory]
    [InlineData(null, State)]
    [InlineData(Code, null)]
    [InlineData(" ", State)]
    public void Callback_WithoutCodeOrState_LandsOnAccountsWithMissingCodeOrState(string? code, string? state)
    {
        var controller = CreateController();

        controller.TrueLayerCallback(code, state, error: null).Should().BeOfType<RedirectResult>()
            .Which.Url.Should().Be($"{Accounts}?connectError=MISSING_CODE_OR_STATE");
        controller.EnableBankingCallback(code, state, error: null).Should().BeOfType<RedirectResult>()
            .Which.Url.Should().Be($"{Accounts}?connectError=MISSING_CODE_OR_STATE");
    }

    [Fact]
    public void TrueLayerCallback_WhenTheBankReportsAnError_LandsOnAccountsWithIt()
    {
        var result = CreateController().TrueLayerCallback(code: null, State, error: "access_denied");

        result.Should().BeOfType<RedirectResult>().Which.Url.Should().Be($"{Accounts}?connectError=access_denied");
        _finalizeTrueLayer.VerifyNoOtherCalls();
    }

    [Fact]
    public void EnableBankingCallback_WhenTheBankReportsAnError_RedirectsWithAFixedCodeAndNeverEchoesTheErrorText()
    {
        var result = CreateController().EnableBankingCallback(code: null, State, error: "access_denied&x=<script>");

        result.Should().BeOfType<RedirectResult>().Which.Url.Should().Be($"{Accounts}?connectError=ENABLEBANKING_CONSENT_REFUSED");
        _finalizeEnableBanking.VerifyNoOtherCalls();
    }

    // The state cookie bound the link to the browser that pressed Connect; nothing reads it any more.
    [Fact]
    public async Task BeginConnect_SetsNoCookie()
    {
        var controller = CreateController(signedIn: true);

        await controller.BeginTrueLayerConnect(new BeginTrueLayerConnectRequest("ob-revolut", "Revolut"), default);
        await controller.BeginEnableBankingConnect(default);

        controller.Response.Headers.SetCookie.Should().BeEmpty();
    }

    [Fact]
    public async Task FinalizeTrueLayer_FinishesTheSignedInPersonsFlowWithTheBanksCode()
    {
        var result = await CreateController(signedIn: true)
            .FinalizeTrueLayerConnect(new FinalizeBankConnectRequest(Code, State));

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(new FinalizeBankConnectResponse(2));
        _finalizeTrueLayer.Verify(
            h => h.Handle(
                It.Is<FinalizeTrueLayerConnectCommand>(c => c.UserId == OwnerId && c.Reference == State && c.Code == Code),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task FinalizeEnableBanking_FinishesTheSignedInPersonsConsentWithTheBanksCode()
    {
        var result = await CreateController(signedIn: true)
            .FinalizeEnableBankingConnect(new FinalizeBankConnectRequest(Code, State));

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(new FinalizeBankConnectResponse(1));
        _finalizeEnableBanking.Verify(
            h => h.Handle(
                It.Is<FinalizeEnableBankingConnectCommand>(c => c.UserId == OwnerId && c.Reference == State && c.Code == Code),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // The bank's code works once: a person leaving Accounts aborts the request, which must not stop the link halfway.
    [Fact]
    public async Task Finalize_KeepsGoingWhenThePersonLeavesThePage()
    {
        var controller = CreateController(signedIn: true);
        using var aborted = new CancellationTokenSource();
        aborted.Cancel();
        controller.HttpContext.RequestAborted = aborted.Token;

        await controller.FinalizeEnableBankingConnect(new FinalizeBankConnectRequest(Code, State));
        await controller.FinalizeTrueLayerConnect(new FinalizeBankConnectRequest(Code, State));

        _finalizeEnableBanking.Verify(
            h => h.Handle(It.IsAny<FinalizeEnableBankingConnectCommand>(), It.Is<CancellationToken>(t => !t.CanBeCanceled)),
            Times.Once);
        _finalizeTrueLayer.Verify(
            h => h.Handle(It.IsAny<FinalizeTrueLayerConnectCommand>(), It.Is<CancellationToken>(t => !t.CanBeCanceled)),
            Times.Once);
    }

    private BankSyncController CreateController(bool signedIn = false)
    {
        var controller = new BankSyncController(
            new Mock<ICommandHandler<ConnectMonobankAccountCommand, ConnectMonobankResult>>().Object,
            new Mock<IQueryHandler<GetAccountsQuery, GetAccountsResult>>().Object,
            new Mock<IQueryHandler<GetAllTransactionsQuery, AllTransactionsResult>>().Object,
            new Mock<IQueryHandler<ListTrueLayerProvidersQuery, IReadOnlyList<TrueLayerProviderDto>>>().Object,
            _beginTrueLayer.Object,
            _finalizeTrueLayer.Object,
            new Mock<ICommandHandler<DisconnectInstitutionCommand, DisconnectInstitutionResult>>().Object,
            Options.Create(new TrueLayerOptions { FrontendRedirectBase = "http://localhost:4200" }),
            _beginEnableBanking.Object,
            _finalizeEnableBanking.Object,
            Options.Create(new EnableBankingOptions { FrontendRedirectBase = "http://localhost:4200/" }),
            new Mock<IBankAccountRepository>().Object,
            new Mock<ITransactionRepository>().Object,
            new Mock<IBackgroundJobClient>().Object,
            new Mock<IRecurringJobManager>().Object,
            new Mock<ISyncJobRepository>().Object,
            new Mock<ITransactionSyncCoordinator>().Object,
            new Mock<IAlertGeneratorService>().Object,
            new Mock<IAccountLifecycle>().Object);

        var httpContext = new DefaultHttpContext();
        if (signedIn)
        {
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, OwnerId.ToString())], "test"));
        }

        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        return controller;
    }
}
