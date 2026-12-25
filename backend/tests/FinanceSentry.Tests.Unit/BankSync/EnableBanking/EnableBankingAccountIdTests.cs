namespace FinanceSentry.Tests.Unit.BankSync.EnableBanking;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.BankSync.Application.Services.CategoryMapping;
using FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;
using Moq;
using Xunit;

/// <summary>
/// Intent (the owner's Revolut card link from Safari, which failed saving the card): an identification hash is longer
/// than the 64-character account id column, so the card is stored under a fixed-length id made from it, and a later
/// session, which gives the card a new uid but the same hash, still finds it.
/// </summary>
public class EnableBankingAccountIdTests
{
    private readonly Mock<IEnableBankingClient> _client = new();

    private EnableBankingAdapter Adapter() =>
        new(_client.Object, Mock.Of<ITransactionCategorizer>(), Mock.Of<IActiveSubscriptionsReader>());

    private static EnableBankingSession SessionWithCard(string sessionId, string uid) => new(
        sessionId,
        [new EnableBankingAccount(uid, EnableBankingFixtures.DocumentedIdentificationHash, EnableBankingAdapter.CardAccountType,
            "Revolut Credit Card", "EUR", null, null)],
        null);

    [Fact]
    public async Task DescribeAsync_StoresTheCardUnderTheSha256HexOfItsIdentificationHash()
    {
        _client.Setup(c => c.GetBalancesAsync("uid-card-1", It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var card = Assert.Single(await Adapter().DescribeAsync(SessionWithCard("session-1", "uid-card-1")));

        Assert.Equal(EnableBankingFixtures.DocumentedHashStoredId, card.ExternalAccountId);
    }

    [Fact]
    public async Task GetBalanceAsync_FindsTheStoredCardInAReapprovedSessionThroughItsHash()
    {
        _client.Setup(c => c.GetSessionAsync("session-2", It.IsAny<CancellationToken>()))
            .ReturnsAsync(SessionWithCard("session-2", "uid-card-2"));
        _client.Setup(c => c.GetBalancesAsync("uid-card-2", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new EnableBankingBalance("ITAV", -183.25m, "EUR")]);

        var owed = await Adapter().GetBalanceAsync("session-2", EnableBankingFixtures.DocumentedHashStoredId, isCard: true);

        Assert.Equal(183.25m, owed);
    }
}
