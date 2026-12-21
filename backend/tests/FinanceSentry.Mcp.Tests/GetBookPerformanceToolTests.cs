using System.Text.Json;
using FinanceSentry.Core.Headlines;
using FinanceSentry.Mcp.Tools;
using FinanceSentry.Modules.Radar.Application.Services;
using FinanceSentry.Modules.Radar.Domain;
using FluentAssertions;
using Moq;
using Xunit;

namespace FinanceSentry.Mcp.Tests;

public sealed class GetBookPerformanceToolTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private readonly Mock<IBookPerformanceService> _performance = new();
    private readonly Mock<IBookIncomeService> _income = new();

    private GetBookPerformanceTool CreateSut() =>
        new(_performance.Object, _income.Object, new FakeIdentityResolver { ResolvedUserId = UserId });

    [Fact]
    public async Task ExecuteAsync_DelegatesToService_WithAllPeriodsWhenNoneRequested()
    {
        var expected = new BookPerformanceResult(
            [new PeriodTwr(BookPerformancePeriod.OneWeek, Today.AddDays(-7), 0.03m, 0.01m, 0.02m, "outperform")],
            Today);

        _performance.Setup(s => s.GetAsync(
                UserId,
                It.Is<IReadOnlyList<BookPerformancePeriod>>(l => l.Count == 5 && l.Contains(BookPerformancePeriod.SinceInception)),
                default))
            .ReturnsAsync(expected);

        var result = await CreateSut().ExecuteAsync(periods: null);

        result.Periods.Should().HaveCount(1);
        result.Periods[0].Verdict.Should().Be("outperform");
    }

    [Fact]
    public async Task ExecuteAsync_PassesRequestedPeriods_WhenProvided()
    {
        var requested = new List<BookPerformancePeriod> { BookPerformancePeriod.OneMonth };
        var expected = new BookPerformanceResult(
            [new PeriodTwr(BookPerformancePeriod.OneMonth, Today.AddMonths(-1), 0.05m, 0.04m, 0.01m, "outperform")],
            Today);

        _performance.Setup(s => s.GetAsync(
                UserId,
                It.Is<IReadOnlyList<BookPerformancePeriod>>(l => l.Count == 1 && l[0] == BookPerformancePeriod.OneMonth),
                default))
            .ReturnsAsync(expected);

        var result = await CreateSut().ExecuteAsync(periods: requested);

        result.Periods.Should().HaveCount(1);
        result.Periods[0].Period.Should().Be(BookPerformancePeriod.OneMonth);
    }

    [Fact]
    public async Task ExecuteAsync_CarriesTheBookHeadline_BesideTheUntypedFields()
    {
        var since = Today.AddDays(-7);
        var book = HeadlineFactory.Change(
            100_000m, 103_000m, HeadlineScope.InvestedBrokerage, since, Today, false,
            new HeadlineSignals { StaleSources = ["brokerage"] });
        _performance.Setup(s => s.GetAsync(UserId, It.IsAny<IReadOnlyList<BookPerformancePeriod>>(), default))
            .ReturnsAsync(new BookPerformanceResult(
                [new PeriodTwr(BookPerformancePeriod.OneWeek, since, 0.03m, 0.01m, 0.02m, "outperform", Book: book)], Today));

        var result = await CreateSut().ExecuteAsync();
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(result, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        var period = json.RootElement.GetProperty("periods")[0];

        period.GetProperty("bookTwr").GetDecimal().Should().Be(0.03m);
        period.GetProperty("verdict").GetString().Should().Be("outperform");
        var headline = period.GetProperty("book");
        headline.GetProperty("amount").GetDecimal().Should().Be(3_000m);
        headline.GetProperty("percent").GetDecimal().Should().Be(3.00m);
        headline.GetProperty("method").GetString().Should().Be("VALUE_CHANGE");
        headline.GetProperty("basis").GetString().Should().Be("START_VALUE");
        headline.GetProperty("scope").GetString().Should().Be("invested_brokerage");
        headline.GetProperty("quality").GetString().Should().Be("DEGRADED");
        headline.GetProperty("basisStatus").GetString().Should().Be("COMPLETE");
        var reason = headline.GetProperty("reasons")[0];
        reason.GetProperty("code").GetString().Should().Be("STALE_SOURCE");
        reason.GetProperty("source").GetString().Should().Be("brokerage");
    }

    [Fact]
    public async Task ExecuteAsync_AttachesTheBooksIncomeReceived()
    {
        var income = new BookIncome(
            Today, new IncomeWindow(120m, 18m, 102m), new IncomeWindow(40m, 6m, 34m), 150m, 0.03m, 0, 0, [], []);
        _performance.Setup(s => s.GetAsync(UserId, It.IsAny<IReadOnlyList<BookPerformancePeriod>>(), default))
            .ReturnsAsync(new BookPerformanceResult([], Today));
        _income.Setup(s => s.GetAsync(UserId, default)).ReturnsAsync(income);

        var result = await CreateSut().ExecuteAsync();

        result.Income.Should().Be(income);
    }

    [Fact]
    public async Task ExecuteAsync_KeepsTheReturns_AndFlagsTheIncome_WhenTheIncomeReadFails()
    {
        var expected = new BookPerformanceResult(
            [new PeriodTwr(BookPerformancePeriod.OneWeek, Today.AddDays(-7), 0.03m, 0.01m, 0.02m, "outperform")],
            Today);
        _performance.Setup(s => s.GetAsync(UserId, It.IsAny<IReadOnlyList<BookPerformancePeriod>>(), default))
            .ReturnsAsync(expected);
        _income.Setup(s => s.GetAsync(UserId, default)).ThrowsAsync(new InvalidOperationException("income read failed"));

        var result = await CreateSut().ExecuteAsync();

        result.Periods.Should().Equal(expected.Periods);
        result.Income.Should().BeNull();
        result.IncomeUnavailable.Should().BeTrue("a null income must not read as a book with no income");
    }

    [Fact]
    public async Task ExecuteAsync_ReturnsEmpty_WhenIdentityUnresolvable()
    {
        var sut = new GetBookPerformanceTool(
            _performance.Object,
            _income.Object,
            new FakeIdentityResolver { ResolvedUserId = null });

        var result = await sut.ExecuteAsync();

        result.Periods.Should().BeEmpty();
        _performance.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ExecuteAsync_UsesAuthenticatedIdentity()
    {
        var expected = BookPerformanceResult.Empty(Today);

        _performance.Setup(s => s.GetAsync(UserId, It.IsAny<IReadOnlyList<BookPerformancePeriod>>(), default))
            .ReturnsAsync(expected);

        var result = await CreateSut().ExecuteAsync(periods: null);

        result.Should().Be(expected);
        _performance.Verify(
            s => s.GetAsync(UserId, It.IsAny<IReadOnlyList<BookPerformancePeriod>>(), default),
            Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_ReturnsUnavailableBookSideUnchanged_WhenServiceReportsNoComparableWindow()
    {
        var expected = new BookPerformanceResult(
            [new PeriodTwr(BookPerformancePeriod.OneYear, Today.AddYears(-1), null, 0.2m, null, null)],
            Today);

        _performance.Setup(s => s.GetAsync(UserId, It.IsAny<IReadOnlyList<BookPerformancePeriod>>(), default))
            .ReturnsAsync(expected);

        var result = await CreateSut().ExecuteAsync(periods: [BookPerformancePeriod.OneYear]);

        var period = result.Periods.Single();
        period.BookTwr.Should().BeNull();
        period.SpyTwr.Should().Be(0.2m);
        period.Delta.Should().BeNull();
        period.Verdict.Should().BeNull();
    }

    [Fact]
    public async Task ExecuteAsync_ReturnsHoldingsBasedFieldsAlongsideTheValueChange()
    {
        var expected = new BookPerformanceResult(
            [new PeriodTwr(
                BookPerformancePeriod.OneWeek, Today.AddDays(-7), 0.5m, 0.05m, 0.45m, "outperform",
                HoldingsBasedReturn: 0m, SpyPriceReturn: 0.025m, HoldingsBasedDelta: -0.025m),
            new PeriodTwr(
                BookPerformancePeriod.OneMonth, Today.AddMonths(-1), 0.5m, 0.05m, 0.45m, "outperform",
                HoldingsBasedUnavailableReason: HoldingsReturnUnavailableReason.MissingPrice,
                HoldingsBasedMissingPriceSymbols: ["BBB"])],
            Today);

        _performance.Setup(s => s.GetAsync(UserId, It.IsAny<IReadOnlyList<BookPerformancePeriod>>(), default))
            .ReturnsAsync(expected);

        var result = await CreateSut().ExecuteAsync();

        var json = System.Text.Json.JsonSerializer.Serialize(result, System.Text.Json.JsonSerializerOptions.Web);
        json.Should().Contain("\"holdingsBasedReturn\":0");
        json.Should().Contain("\"spyPriceReturn\":0.025");
        json.Should().Contain("\"holdingsBasedUnavailableReason\":\"MissingPrice\"");
        json.Should().Contain("\"holdingsBasedMissingPriceSymbols\":[\"BBB\"]");
        json.Should().Contain("\"bookTwr\":0.5");
    }
}
