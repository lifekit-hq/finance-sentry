namespace FinanceSentry.Tests.Unit.BankSync.Application;

using System.Security.Claims;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.BankSync.API.Controllers;
using FinanceSentry.Modules.BankSync.API.Responses;
using FinanceSentry.Modules.BankSync.Application.Services;
using FinanceSentry.Modules.BankSync.Domain.Repositories;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

/// <summary>
/// <c>GET /dashboard/spending-summary</c>: the ledger's outflow, top category and money in follow the
/// account and day range asked for, in the profile's base currency. <c>GET /dashboard/merchant-spend</c>:
/// the spend at a chosen transaction's merchant, in the same currency.
/// </summary>
public sealed class DashboardSpendingSummaryTests : IDisposable
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid AccountId = Guid.NewGuid();
    private static readonly Guid NotSpendingId = Guid.NewGuid();

    public void Dispose() => CurrencyConverter.UpdateRates(CurrencyConverter.FallbackRates);

    private static (DashboardController Controller, Mock<IFlowBreakdownService> Breakdown) Build(string? profileCurrency)
    {
        var breakdown = new Mock<IFlowBreakdownService>();
        breakdown
            .Setup(b => b.GetSpendingSummaryAsync(UserId, It.IsAny<Guid?>(), It.IsAny<DateOnly?>(), It.IsAny<DateOnly?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SpendingSummary(1080m, "GROCERIES", [new CategorySpendUsd("GROCERIES", 756m), new CategorySpendUsd("TRAVEL", 324m)], [NotSpendingId], 2160m));
        var reader = new Mock<IUserBaseCurrencyReader>();
        reader.Setup(r => r.GetAsync(UserId, It.IsAny<CancellationToken>())).ReturnsAsync(profileCurrency!);

        var controller = new DashboardController(
            Mock.Of<IDashboardQueryService>(), Mock.Of<ITransactionRepository>(), Mock.Of<IBankAccountRepository>(),
            Mock.Of<ITransferDetectionService>(), breakdown.Object, reader.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", UserId.ToString())], "test")),
                },
            },
        };
        return (controller, breakdown);
    }

    [Fact]
    public async Task ForwardsTheAccountAndRange_AndAnswersInTheBaseCurrency()
    {
        var (controller, breakdown) = Build("EUR");
        var from = new DateOnly(2026, 10, 1);
        var to = new DateOnly(2026, 10, 23);

        var ok = (OkObjectResult)await controller.GetSpendingSummary(AccountId, from, to);

        var body = (SpendingSummaryResponse)ok.Value!;
        body.Currency.Should().Be("EUR");
        body.Outflow.Should().Be(1000m);
        body.TopCategory.Should().Be("GROCERIES");
        // 1080 USD -> 1000 EUR at the fallback rate (756 -> 700, 324 -> 300): the categories convert like the total does.
        body.Categories.Should().Equal(
            new SpendingCategoryResponse("GROCERIES", 700m),
            new SpendingCategoryResponse("TRAVEL", 300m));
        body.NotSpendingIds.Should().Equal(NotSpendingId);
        // Money in converts like the outflow: 2160 USD -> 2000 EUR.
        body.Inflow.Should().Be(2000m);
        breakdown.Verify(b => b.GetSpendingSummaryAsync(UserId, AccountId, from, to, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UnsetBase_AnswersInUsd()
    {
        var (controller, _) = Build(null);

        var ok = (OkObjectResult)await controller.GetSpendingSummary();

        var body = (SpendingSummaryResponse)ok.Value!;
        body.Currency.Should().Be("USD");
        body.Outflow.Should().Be(1080m);
    }

    [Fact]
    public async Task ARangeEndingBeforeItStarts_IsRejected()
    {
        var (controller, breakdown) = Build("USD");

        var result = await controller.GetSpendingSummary(null, new DateOnly(2026, 10, 23), new DateOnly(2026, 10, 1));

        result.Should().BeOfType<BadRequestObjectResult>();
        breakdown.Verify(b => b.GetSpendingSummaryAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<DateOnly?>(), It.IsAny<DateOnly?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task MerchantSpend_AnswersInTheBaseCurrency_NamingTheDayItCountsFrom()
    {
        var (controller, breakdown) = Build("EUR");
        var transactionId = Guid.NewGuid();
        var from = new DateOnly(2026, 10, 1);
        breakdown
            .Setup(b => b.GetMerchantSpendAsync(UserId, transactionId, from, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MerchantSpend("out", 108m, 4));

        var ok = (OkObjectResult)await controller.GetMerchantSpend(transactionId, from);

        ok.Value.Should().Be(new MerchantSpendResponse("out", 100m, "EUR", 4, from));
    }

    [Fact]
    public async Task MerchantSpend_WithNothingToSay_AnswersNoContent()
    {
        var (controller, breakdown) = Build("EUR");
        breakdown
            .Setup(b => b.GetMerchantSpendAsync(UserId, It.IsAny<Guid>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((MerchantSpend?)null);

        var result = await controller.GetMerchantSpend(Guid.NewGuid(), new DateOnly(2026, 10, 1));

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task MerchantSpend_FromAfterToday_IsRejected()
    {
        var (controller, breakdown) = Build("EUR");

        var result = await controller.GetMerchantSpend(Guid.NewGuid(), DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2));

        result.Should().BeOfType<BadRequestObjectResult>();
        breakdown.Verify(b => b.GetMerchantSpendAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
