namespace FinanceSentry.Tests.Unit.BankSync.Application;

using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Modules.BankSync.Infrastructure.TrueLayer;
using FluentAssertions;
using Moq;
using Xunit;

public partial class ScheduledSyncServiceTests
{
    // Intent: a strong-customer-authentication wall (AIB) that answers access_denied to a transaction read must not fail
    // the account every cycle. The balance still refreshes, and the transaction watermark stays put so a user-present
    // sync backfills from the same point.
    [Fact]
    public async Task SyncTrueLayer_TransactionsAccessDenied_DegradesToABalanceOnlySync()
    {
        var h = BuildSut();
        var watermark = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);
        h.Account.LastTransactionSyncAt = watermark;
        h.Account.CurrentBalance = 10m;
        ThrowFromProvider(h, new TrueLayerException(
            "TRUELAYER_FORBIDDEN", "TrueLayer API error (403) on /data/v1/accounts/tl-acc-1/transactions.", 403) { AccessDenied = true });
        h.TrueLayerClient
            .Setup(c => c.GetBalanceAsync("access-token", h.Account.ExternalAccountId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrueLayerAccountBalance(Current: 123.45m, Available: 120m, Currency: "EUR"));

        var result = await SyncAsync(h);

        result.Success.Should().BeTrue();
        result.ErrorCode.Should().BeNull();
        h.Account.SyncStatus.Should().Be("active");
        h.Account.CurrentBalance.Should().Be(123.45m);
        h.Account.LastTransactionSyncAt.Should().Be(watermark);
        h.JobRepo.Verify(r => r.UpdateAsync(
            It.Is<SyncJob>(j => j.Status == "success" && j.TransactionCountFetched == 0), It.IsAny<CancellationToken>()),
            Times.Once);
        VerifyNoSyncFailureAlert(h);
    }
}
