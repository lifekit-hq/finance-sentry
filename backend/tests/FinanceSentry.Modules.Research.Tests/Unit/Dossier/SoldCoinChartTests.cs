namespace FinanceSentry.Modules.Research.Tests.Unit.Dossier;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Infrastructure.Fx;
using FinanceSentry.Modules.Research.Application.Queries;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain.Ports;
using FinanceSentry.Modules.Research.Tests.Recommendations;
using FluentAssertions;
using Moq;
using Xunit;

/// <summary>
/// Goal (FIS-47): the dossier's charts quote a coin the owner's crypto venues recorded under its dollar pair after the
/// coin is sold. The bare symbol is a listed fund (Grayscale Ethereum Mini Trust ETF for ETH, Bitwise XRP ETF for XRP),
/// and with no holding left to say the symbol is a coin, both charts drew the fund. Readings: <see cref="CoinPairReadings"/>.
/// </summary>
public sealed class SoldCoinChartTests
{
    private static readonly IBookFiguresService NothingHeld = new FixedBookFigures(BookFigures.Empty);

    [Fact]
    public async Task AssetChart_DrawsACoinTheOwnerSold_UnderItsDollarPair()
    {
        var handler = new GetAssetChartQueryHandler(
            NothingHeld,
            new FixedCoinSymbolReader("ETH"),
            CoinPairReadings.PriceHistorySource(),
            new PositionReturnsReader(Mock.Of<IPositionLedgerSource>(), Mock.Of<IHistoricalExchangeRateService>()));

        var chart = await handler.Handle(new GetAssetChartQuery(Guid.NewGuid(), "ETH", ChartRange.OneYear), CancellationToken.None);

        chart.Points[0].Close.Should().Be(1383.4368m);
        chart.Points[^1].Close.Should().Be(1569.3199m);
    }

    [Fact]
    public async Task PriceBars_ReadACoinTheOwnerSold_UnderItsDollarPair()
    {
        var handler = new GetAssetPriceBarsQueryHandler(
            NothingHeld, new FixedCoinSymbolReader("XRP"), CoinPairReadings.PriceBarSource());

        var bars = await handler.Handle(new GetAssetPriceBarsQuery(Guid.NewGuid(), "XRP", null, null), CancellationToken.None);

        bars.Bars.Select(b => b.Close).Should().Equal(0.7794m, 0.7746m, 0.8122m);
        bars.WeekRange!.High.Should().Be(0.8228m);
    }
}
