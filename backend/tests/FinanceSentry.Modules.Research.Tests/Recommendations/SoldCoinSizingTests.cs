namespace FinanceSentry.Modules.Research.Tests.Recommendations;

using FluentAssertions;
using Xunit;

/// <summary>
/// Goal (FIS-47): a proposal on a coin the owner's crypto venues recorded is sized at the coin's dollar pair after the
/// coin is sold. The bare XRP is the Bitwise XRP ETF (9.113 against the coin's 0.8117, <see cref="CoinPairReadings"/>),
/// and with no holding left to say XRP is a coin, a buy-back was sized at the fund's price in whole units.
/// </summary>
public sealed class SoldCoinSizingTests
{
    [Fact]
    public async Task ABuyBackOfASoldCoin_IsPricedAtItsDollarPair_InFractionalUnits()
    {
        var reader = RecommendationTestBook.Reader(
            RecommendationTestBook.With(50_000m), CoinPairReadings.MarketData(), new FixedCoinSymbolReader("XRP"));

        var position = await reader.ReadAsync(Guid.NewGuid(), "XRP", CancellationToken.None);

        position.Should().NotBeNull();
        position!.Held.Should().BeFalse();
        position.UnitPriceUsd.Should().Be(0.8117m);
        position.LimitPrice.Should().Be(0.8117m);
        position.LimitCurrency.Should().Be("USD");
        position.Fractional.Should().BeTrue();
    }
}
