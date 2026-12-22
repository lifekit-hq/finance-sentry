namespace FinanceSentry.Tests.Unit.BankSync.Infrastructure;

using FinanceSentry.Core.Connections;
using FinanceSentry.Modules.BankSync.Domain.Repositories;
using FinanceSentry.Modules.BankSync.Infrastructure.Jobs;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

/// <summary>
/// Unit tests for <see cref="StaleSyncReaperJob"/> (TrueLayer #3). Verifies the startup sweep releases
/// syncs orphaned by a crash/restart — the deadlock that froze Revolut for 5 days.
/// </summary>
public class StaleSyncReaperJobTests
{
    private static readonly DateTime StartedAt = new(2026, 10, 14, 9, 0, 0, DateTimeKind.Utc);

    private readonly Mock<ISyncJobRepository> _jobs = new();
    private readonly Mock<IBankAccountRepository> _accounts = new();

    [Fact]
    public async Task Startup_ReapsRunningJobAndSyncingAccount()
    {
        await MakeReaper().ExecuteAsync(StartedAt);

        _jobs.Verify(r => r.FailRunningUnscopedAsync(
            StartedAt, It.IsAny<string>(), "STALE_JOB_REAPED", It.IsAny<CancellationToken>()), Times.Once);
        _accounts.Verify(r => r.ReleaseSyncClaimsUnscopedAsync(StartedAt, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Startup_ReapedSync_IsOursAndLeavesTheConnectionHealthAsItWas()
    {
        // Connection health (Option B, S2): an orphaned sync is internal, never a provider failure, so the reaper
        // records no attempt - the streak neither grows nor resets, and no alert can follow from it.
        _accounts.Setup(r => r.ReleaseSyncClaimsUnscopedAsync(StartedAt, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        await MakeReaper().ExecuteAsync(StartedAt);

        _accounts.Verify(r => r.SaveHealthUnscopedAsync(
            It.IsAny<Guid>(), It.IsAny<ConnectionHealth>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private StaleSyncReaperJob MakeReaper()
        => new(_jobs.Object, _accounts.Object, Mock.Of<ILogger<StaleSyncReaperJob>>());
}
