namespace FinanceSentry.Tests.Unit.BankSync.Application;

using FinanceSentry.Modules.BankSync.Application.Services;
using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Modules.BankSync.Domain.Repositories;
using FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;
using FluentAssertions;
using Moq;
using Xunit;

public partial class ScheduledSyncServiceTests
{
    // Intent (FIS-26 card-feed): at most four syncs a day for the Enable Banking card; the fifth is skipped, not failed.
    [Fact]
    public async Task PerformFullSyncAsync_EnableBankingAtItsDailyCap_SkipsWithoutAJobAndReleasesTheClaim()
    {
        var h = BuildSut(provider: "enablebanking");
        h.JobRepo.Setup(r => r.CountSucceededSinceAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(4);

        var result = await h.Sut.PerformFullSyncAsync(h.Account.Id);

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be(ScheduledSyncService.RateLimitedCode);
        h.JobRepo.Verify(r => r.AddAsync(It.IsAny<SyncJob>(), It.IsAny<CancellationToken>()), Times.Never);
        h.AccountRepo.Verify(r => r.ReleaseSyncUnscopedAsync(h.Account.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task PerformFullSyncAsync_EnableBankingUnderItsDailyCap_CreatesTheJob()
    {
        var h = BuildSut(provider: "enablebanking");
        h.JobRepo.Setup(r => r.CountSucceededSinceAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(3);

        await h.Sut.PerformFullSyncAsync(h.Account.Id);

        h.JobRepo.Verify(r => r.AddAsync(It.IsAny<SyncJob>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    // Intent (review of FIS-28): the consent-end read in the failure path must never keep the claim held.
    [Fact]
    public async Task PerformFullSyncAsync_EnableBankingRefusalWhoseConsentReadFails_StillFailsTheJobAndReleasesTheAccount()
    {
        var connections = new Mock<IEnableBankingConnectionRepository>();
        connections.Setup(r => r.GetByIdUnscopedAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EnableBankingException("ENABLEBANKING_REFUSED", "refused", 401));
        var h = BuildSut(provider: "enablebanking", enableBankingConnections: connections);
        h.Account.EnableBankingConnectionId = Guid.NewGuid();

        var result = await h.Sut.PerformFullSyncAsync(h.Account.Id);

        result.Success.Should().BeFalse();
        h.JobRepo.Verify(r => r.UpdateAsync(It.Is<SyncJob>(j => j.Status == "failed"), It.IsAny<CancellationToken>()), Times.AtLeastOnce);
        h.AccountRepo.Verify(r => r.UpdateAsync(It.IsAny<BankAccount>(), It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }
}
