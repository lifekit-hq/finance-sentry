namespace FinanceSentry.Modules.Research.Tests.Scorecards;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Queries;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Infrastructure.Caching;
using FinanceSentry.Modules.Research.Tests.Unit;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

/// <summary>
/// What the price tag is fed (FIS-77 plan: a fair-value range from the DCF and the peer comparison): the DCF's own range, else
/// its value per share; the peer median; a pence quote converted to pounds; a model that throws read as missing and not cached.
/// </summary>
public sealed class FairValueReaderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

    private static DcfValuationResult Dcf(string currency, decimal value, decimal? low, decimal? high) =>
        DcfValuationResult.ForNonEquity("ACME", Now) with
        {
            NotApplicable = false,
            Currency = currency,
            Summary = new DcfSummary(value, value, 0m, low, high, null, 0m, 0m),
        };

    private static CompsValuationResult Comps(string currency, decimal? median) =>
        CompsValuationResult.Unavailable("ACME") with
        {
            Currency = currency,
            Summary = new CompsSummary(null, null, null, null, null, null, null, median, null, null),
        };

    private static (FairValueReader Reader, Mock<IQueryHandler<GetDcfValuationQuery, DcfValuationResult>> Dcf) Build(
        Func<DcfValuationResult> dcf, Func<CompsValuationResult> comps)
    {
        var dcfHandler = new Mock<IQueryHandler<GetDcfValuationQuery, DcfValuationResult>>();
        dcfHandler.Setup(h => h.Handle(It.IsAny<GetDcfValuationQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => dcf());
        var compsHandler = new Mock<IQueryHandler<GetCompsValuationQuery, CompsValuationResult>>();
        compsHandler.Setup(h => h.Handle(It.IsAny<GetCompsValuationQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => comps());
        var clock = new ManualTimeProvider(Now);
        return (
            new FairValueReader(
                dcfHandler.Object, compsHandler.Object, new TtlCache<FairValueRead>(clock, TimeSpan.FromHours(24), 10), clock,
                NullLogger<FairValueReader>.Instance),
            dcfHandler);
    }

    [Fact]
    public async Task ReadsTheDcfRange_AndThePeerMedian()
    {
        var (reader, _) = Build(() => Dcf("USD", 130m, 110m, 150m), () => Comps("USD", 125m));

        var read = await reader.ReadAsync("acme", CancellationToken.None);

        read.Should().Be(new FairValueRead(110m, 150m, "USD", 125m, "USD"));
    }

    [Fact]
    public async Task ADcfWithNoRange_UsesItsValuePerShareAsBothEnds()
    {
        var (reader, _) = Build(() => Dcf("USD", 130m, null, null), () => Comps("USD", null));

        var read = await reader.ReadAsync("ACME", CancellationToken.None);

        read.DcfLow.Should().Be(130m);
        read.DcfHigh.Should().Be(130m);
        read.PeerValue.Should().BeNull();
    }

    [Fact]
    public async Task APenceQuote_IsReadInPounds()
    {
        var (reader, _) = Build(() => Dcf("GBp", 13000m, 11000m, 15000m), () => Comps("GBp", 12500m));

        var read = await reader.ReadAsync("ACME", CancellationToken.None);

        read.Should().Be(new FairValueRead(110m, 150m, "GBP", 125m, "GBP"));
    }

    [Fact]
    public async Task AModelThatThrows_IsMissing_AndTheDayIsNotCached()
    {
        var calls = 0;
        var (reader, dcf) = Build(
            () => ++calls == 1 ? throw new HttpRequestException("down") : Dcf("USD", 130m, 110m, 150m),
            () => Comps("USD", 125m));

        var first = await reader.ReadAsync("ACME", CancellationToken.None);
        var second = await reader.ReadAsync("ACME", CancellationToken.None);

        first.DcfLow.Should().BeNull();
        first.PeerValue.Should().Be(125m, "the other model is still read");
        second.DcfLow.Should().Be(110m);
        dcf.Verify(h => h.Handle(It.IsAny<GetDcfValuationQuery>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    // FIS-100 reason fix: a model that answered without a figure hands its own reason on.
    [Fact]
    public async Task AModelWithNoFigure_CarriesItsReason()
    {
        var (reader, _) = Build(
            () => DcfValuationResult.NotEvaluable(
                "ACME", null, "USD", "NO_OPERATING_PROFIT", "the 3-year average margin is not positive", Now),
            () => CompsValuationResult.Unavailable("ACME") with { NotEvaluableReason = "INSUFFICIENT_PEERS" });

        var read = await reader.ReadAsync("ACME", CancellationToken.None);

        read.DcfLow.Should().BeNull();
        read.PeerValue.Should().BeNull();
        read.DcfReason.Should().Be("NO_OPERATING_PROFIT");
        read.DcfDetail.Should().Be("the 3-year average margin is not positive");
        read.PeerReason.Should().Be("INSUFFICIENT_PEERS");
    }

    [Fact]
    public async Task AGoodDay_IsCached()
    {
        var (reader, dcf) = Build(() => Dcf("USD", 130m, 110m, 150m), () => Comps("USD", 125m));

        await reader.ReadAsync("ACME", CancellationToken.None);
        await reader.ReadAsync("ACME", CancellationToken.None);

        dcf.Verify(h => h.Handle(It.IsAny<GetDcfValuationQuery>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}
