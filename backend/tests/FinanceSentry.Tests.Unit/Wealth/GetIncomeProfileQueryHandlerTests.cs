namespace FinanceSentry.Tests.Unit.Wealth;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Modules.Wealth.Application.Queries;
using FluentAssertions;
using Moq;
using Xunit;

/// <summary>SCR-136 trim: the income profile reports what landed and no longer reads any declared income.</summary>
public sealed class GetIncomeProfileQueryHandlerTests
{
    private static readonly Guid UserId = Guid.Parse("99999999-9999-9999-9999-999999999999");

    private readonly Mock<IQueryHandler<GetCashflowProfileQuery, CashflowProfileResponse>> _cashflow = new();

    private Task<IncomeProfileResponse> Read(CashflowProfileResponse observed)
    {
        _cashflow
            .Setup(c => c.Handle(It.Is<GetCashflowProfileQuery>(q => q.UserId == UserId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(observed);
        return new GetIncomeProfileQueryHandler(_cashflow.Object).Handle(new GetIncomeProfileQuery(UserId), CancellationToken.None);
    }

    [Fact]
    public async Task TheObservedMonthlyIncome_IsTheCashflowProfilesMedianMonth()
    {
        var profile = await Read(new CashflowProfileResponse(
            CashflowProfileStatus.Shown, 6, "2026-03", "2026-08", 3_700m, 2_000m, 0.3m, 6m, null, null, false));

        (profile.ObservedMonthlyUsd, profile.ObservedReason).Should().Be((3_700m, (string?)null));
        profile.Disclosure.Should().Contain("never a trading signal");
    }

    [Fact]
    public async Task WithTooLittleHistory_TheFigureIsWithheld_WithTheCashflowReason()
    {
        var profile = await Read(new CashflowProfileResponse(
            CashflowProfileStatus.InsufficientHistory, 1, null, null, null, null, null, null, null, null, false,
            CashflowProfileReasons.InsufficientMonths));

        (profile.ObservedMonthlyUsd, profile.ObservedReason).Should()
            .Be(((decimal?)null, (string?)CashflowProfileReasons.InsufficientMonths));
    }
}
