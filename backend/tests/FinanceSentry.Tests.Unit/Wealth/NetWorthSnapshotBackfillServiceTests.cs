namespace FinanceSentry.Tests.Unit.Wealth;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Wealth.Domain;
using FinanceSentry.Modules.Wealth.Domain.Repositories;
using FinanceSentry.Modules.Wealth.Infrastructure.Jobs;
using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;

/// <summary>The startup snapshot catch-up (#254): it fills each day since the latest snapshot and refreshes a stale one for today.</summary>
public class NetWorthSnapshotBackfillServiceTests
{
    private static readonly Guid UserId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    // The backfill takes this clock, so the dates a test expects and the backfill's today are one reading, even when
    // a run crosses UTC midnight.
    private static readonly TimeProvider Clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 21, 23, 59, 0, TimeSpan.Zero));
    private static readonly DateOnly Today = DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime);

    private static NetWorthSnapshotJob BuildJob(List<DateOnly> capturedDates)
    {
        var bankingTotalsMock = new Mock<IBankingTotalsReader>();
        bankingTotalsMock.Setup(r => r.GetActiveUserIdsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([UserId]);
        bankingTotalsMock.Setup(r => r.GetTotalUsdAsync(UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1000m);

        var cryptoMock = new Mock<ICryptoHoldingsReader>();
        cryptoMock.Setup(r => r.GetHoldingsAsync(UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var brokerageMock = new Mock<IBrokerageHoldingsReader>();
        brokerageMock.Setup(r => r.GetHoldingsAsync(UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var snapshotServiceMock = new Mock<INetWorthSnapshotService>();
        snapshotServiceMock
            .Setup(s => s.PersistSnapshotAsync(UserId, It.IsAny<NetWorthSnapshotData>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, NetWorthSnapshotData, CancellationToken>((_, data, _) => capturedDates.Add(data.SnapshotDate))
            .Returns(Task.CompletedTask);

        return new NetWorthSnapshotJob(
            bankingTotalsMock.Object,
            cryptoMock.Object,
            brokerageMock.Object,
            snapshotServiceMock.Object,
            Mock.Of<IBookFiguresService>(b => b.ReadAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()) == Task.FromResult(BookFigures.Empty)));
    }

    [Fact]
    public async Task BackfillAsync_FillsMissingDates_AndRefreshesStaleTodaySnapshot()
    {
        var capturedDates = new List<DateOnly>();
        var job = BuildJob(capturedDates);
        var snapshotRepositoryMock = new Mock<INetWorthSnapshotRepository>();
        snapshotRepositoryMock
            .Setup(r => r.GetLatestByUserIdUnscopedAsync(UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new NetWorthSnapshot
            {
                Id = Guid.NewGuid(),
                UserId = UserId,
                SnapshotDate = Today.AddDays(-3),
                TakenAt = Clock.GetUtcNow().AddHours(-48),
            });

        var bankingTotalsMock = new Mock<IBankingTotalsReader>();
        bankingTotalsMock.Setup(r => r.GetActiveUserIdsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([UserId]);

        var sut = new NetWorthSnapshotBackfillService(
            bankingTotalsMock.Object,
            snapshotRepositoryMock.Object,
            job,
            Clock);

        await sut.BackfillAsync();

        capturedDates.Should().Equal(
            Today.AddDays(-2),
            Today.AddDays(-1),
            Today);
    }

    [Fact]
    public async Task BackfillAsync_DoesNothingForFreshSnapshot()
    {
        var capturedDates = new List<DateOnly>();
        var job = BuildJob(capturedDates);
        var snapshotRepositoryMock = new Mock<INetWorthSnapshotRepository>();
        snapshotRepositoryMock
            .Setup(r => r.GetLatestByUserIdUnscopedAsync(UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new NetWorthSnapshot
            {
                Id = Guid.NewGuid(),
                UserId = UserId,
                SnapshotDate = Today,
                TakenAt = Clock.GetUtcNow(),
            });

        var bankingTotalsMock = new Mock<IBankingTotalsReader>();
        bankingTotalsMock.Setup(r => r.GetActiveUserIdsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([UserId]);

        var sut = new NetWorthSnapshotBackfillService(
            bankingTotalsMock.Object,
            snapshotRepositoryMock.Object,
            job,
            Clock);

        await sut.BackfillAsync();

        capturedDates.Should().BeEmpty();
    }
}
