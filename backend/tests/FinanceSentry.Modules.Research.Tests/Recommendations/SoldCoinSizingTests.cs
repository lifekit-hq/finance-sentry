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

    /// <summary>
    /// Goal: a buy-back of a sold coin names the crypto venue that recorded it in its order line. With no holding left
    /// to name a venue, every name not held went to IBKR, where the coin never traded. <c>revolut_x</c> is the provider
    /// slug that venue's records carry.
    /// </summary>
    [Fact]
    public async Task ABuyBackOfASoldCoin_GoesToTheCryptoVenueThatRecordedIt()
    {
        var reader = RecommendationTestBook.Reader(
            RecommendationTestBook.With(50_000m), CoinPairReadings.MarketData(), FixedCoinSymbolReader.On("revolut_x", "XRP"));

        var position = await reader.ReadAsync(Guid.NewGuid(), "XRP", CancellationToken.None);

        position!.Venue.Should().Be("Revolut X");
    }

    /// <summary>
    /// Goal (FIS-48): a coin no crypto venue of the owner ever recorded, recorded as a coin on a thesis, reads its price
    /// under its dollar pair. With no venue record the coin has no venue to name, and its sizing must still read the
    /// pair, never the Bitwise XRP ETF that answers to the bare symbol.
    /// </summary>
    [Fact]
    public async Task AProposalOnACoinOnlyAThesisRecords_IsPricedAtItsDollarPair_InFractionalUnits()
    {
        var reader = RecommendationTestBook.Reader(
            RecommendationTestBook.With(50_000m), CoinPairReadings.MarketData(), FixedCoinSymbolReader.OnThesis("XRP"));

        var position = await reader.ReadAsync(Guid.NewGuid(), "XRP", CancellationToken.None);

        position!.UnitPriceUsd.Should().Be(0.8117m);
        position.Fractional.Should().BeTrue();
    }
}
