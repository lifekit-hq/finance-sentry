namespace FinanceSentry.Tests.Unit.BankSync.API;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.BankSync.API.Controllers;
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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Npgsql;
using Xunit;

/// <summary>
/// Intent (FIS-26 card-feed, same rule as the TrueLayer callback): the Enable Banking callback is JWT-exempt, so it
/// finalizes only in the browser that started the connect flow and presents the state cookie.
/// </summary>
public class EnableBankingCallbackStateBindingTests
{
    private const string OwnerState = "0f8fad5bd9cb469fa16570867728950e";
    private const string OtherState = "7c9e6679742540de944be07fc1f90ae7";
    private const string StateCookie = "fs_enablebanking_state";
    private const string Code = "auth-code";

    private readonly Mock<ICommandHandler<FinalizeEnableBankingConnectCommand, FinalizeEnableBankingConnectResult>> _finalize = new();

    [Fact]
    public async Task Callback_WithoutStateCookie_IsRejectedAndNotFinalized()
    {
        var controller = CreateController();

        var result = await controller.EnableBankingCallback(Code, OwnerState, error: null);

        result.Should().BeOfType<RedirectResult>().Which.Url.Should().EndWith("connectError=ENABLEBANKING_STATE_MISMATCH");
        VerifyNotFinalized();
    }

    [Fact]
    public async Task Callback_WithStateCookieOfAnotherFlow_IsRejectedAndNotFinalized()
    {
        var controller = CreateController(stateCookie: OtherState);

        var result = await controller.EnableBankingCallback(Code, OwnerState, error: null);

        result.Should().BeOfType<RedirectResult>().Which.Url.Should().EndWith("connectError=ENABLEBANKING_STATE_MISMATCH");
        VerifyNotFinalized();
    }

    [Fact]
    public async Task Callback_InTheBrowserThatStartedTheFlow_FinalizesWithItsStateAndCode()
    {
        _finalize
            .Setup(h => h.Handle(It.IsAny<FinalizeEnableBankingConnectCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FinalizeEnableBankingConnectResult(Guid.NewGuid(), 1, [Guid.NewGuid()]));
        var controller = CreateController(stateCookie: OwnerState);

        var result = await controller.EnableBankingCallback(Code, OwnerState, error: null);

        result.Should().BeOfType<RedirectResult>().Which.Url.Should().EndWith("connected=enablebanking");
        _finalize.Verify(
            h => h.Handle(It.Is<FinalizeEnableBankingConnectCommand>(c => c.Reference == OwnerState && c.Code == Code), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Callback_WhenTheBankReportsAnError_RedirectsWithAFixedCodeAndNeverEchoesTheErrorText()
    {
        var controller = CreateController(stateCookie: OwnerState);

        var result = await controller.EnableBankingCallback(code: null, OwnerState, error: "access_denied&x=<script>");

        result.Should().BeOfType<RedirectResult>().Which.Url.Should().EndWith("connectError=ENABLEBANKING_CONSENT_REFUSED");
        VerifyNotFinalized();
    }

    // Intent (the owner's Revolut card link from Safari): saving the card failed in the database and the browser showed the
    // API's raw JSON error; every failure of the callback lands on Accounts with a code instead.
    [Fact]
    public async Task Callback_WhenFinalizingFailsOutsideEnableBanking_RedirectsToAccountsWithAConnectFailedCode()
    {
        _finalize
            .Setup(h => h.Handle(It.IsAny<FinalizeEnableBankingConnectCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(CardInsertRefused());
        var controller = CreateController(stateCookie: OwnerState);

        var result = await controller.EnableBankingCallback(Code, OwnerState, error: null);

        result.Should().BeOfType<RedirectResult>().Which.Url.Should()
            .Be("http://localhost:4200/accounts/list?connectError=ENABLEBANKING_CONNECT_FAILED");
    }

    /// <summary>What Postgres answered the card's insert with: the identification hash ran past its column.</summary>
    private static DbUpdateException CardInsertRefused() => new(
        "An error occurred while saving the entity changes. See the inner exception for details.",
        new PostgresException(
            "value too long for type character varying(64)", "ERROR", "ERROR", PostgresErrorCodes.StringDataRightTruncation));

    private void VerifyNotFinalized() =>
        _finalize.Verify(
            h => h.Handle(It.IsAny<FinalizeEnableBankingConnectCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);

    private BankSyncController CreateController(string? stateCookie = null)
    {
        var configuration = Options.Create(new TrueLayerOptions());

        var controller = new BankSyncController(
            new Mock<ICommandHandler<ConnectMonobankAccountCommand, ConnectMonobankResult>>().Object,
            new Mock<IQueryHandler<GetAccountsQuery, GetAccountsResult>>().Object,
            new Mock<IQueryHandler<GetAllTransactionsQuery, AllTransactionsResult>>().Object,
            new Mock<IQueryHandler<ListTrueLayerProvidersQuery, IReadOnlyList<TrueLayerProviderDto>>>().Object,
            new Mock<ICommandHandler<BeginTrueLayerConnectCommand, BeginTrueLayerConnectResult>>().Object,
            new Mock<ICommandHandler<FinalizeTrueLayerConnectCommand, FinalizeTrueLayerConnectResult>>().Object,
            new Mock<ICommandHandler<DisconnectInstitutionCommand, DisconnectInstitutionResult>>().Object,
            configuration,
            new Mock<ICommandHandler<BeginEnableBankingConnectCommand, BeginEnableBankingConnectResult>>().Object,
            _finalize.Object,
            Options.Create(new EnableBankingOptions { FrontendRedirectBase = "http://localhost:4200" }),
            NullLogger<BankSyncController>.Instance,
            new Mock<IBankAccountRepository>().Object,
            new Mock<ITransactionRepository>().Object,
            new Mock<IBackgroundJobClient>().Object,
            new Mock<IRecurringJobManager>().Object,
            new Mock<ISyncJobRepository>().Object,
            new Mock<ITransactionSyncCoordinator>().Object,
            new Mock<IAlertGeneratorService>().Object,
            new Mock<IAccountLifecycle>().Object,
            Mock.Of<IHostEnvironment>(e => e.EnvironmentName == Environments.Development));

        var httpContext = new DefaultHttpContext();
        if (stateCookie != null)
            httpContext.Request.Headers.Cookie = $"{StateCookie}={stateCookie}";

        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        return controller;
    }
}
