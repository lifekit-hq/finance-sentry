namespace FinanceSentry.Modules.Research.Tests.Retrieval;

using FinanceSentry.Modules.Research.Application.Queries;
using FinanceSentry.Modules.Research.Domain;
using FluentAssertions;
using Xunit;

public class GetResearchContextQueryHandlerTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private static GetResearchContextQuery Query(Guid? thesisId = null, string? ticker = null)
        => new(UserId, thesisId, ticker);

    [Fact]
    public async Task Handle_ReturnsTheThesisSummary_ForAThesisId()
    {
        var thesis = new InvestmentThesis
        {
            UserId = UserId, Ticker = "MU", ThesisText = "DRAM recovery.", NarrativeFalsifiers = ["Contract prices fall for two quarters"],
        };
        var theses = new FakeThesisRepository();
        theses.Theses.Add(thesis);
        var handler = new GetResearchContextQueryHandler(theses);

        var packet = await handler.Handle(Query(thesisId: thesis.Id), CancellationToken.None);

        packet.SubjectType.Should().Be("Thesis");
        packet.SubjectId.Should().Be(thesis.Id);
        packet.Ticker.Should().Be("MU");
        packet.Thesis!.Summary.Should().Be("DRAM recovery.");
        packet.Thesis.IsBroken.Should().BeFalse();
        packet.Thesis.NarrativeFalsifiers.Should().Equal("Contract prices fall for two quarters");
    }

    [Fact]
    public async Task Handle_TickerWithoutThesis_ReturnsNullThesis()
    {
        var handler = new GetResearchContextQueryHandler(new FakeThesisRepository());

        var packet = await handler.Handle(Query(ticker: "mu"), CancellationToken.None);

        packet.SubjectType.Should().Be("Ticker");
        packet.Thesis.Should().BeNull("no thesis context exists for the ticker");
        packet.Ticker.Should().Be("MU");
    }

    [Fact]
    public async Task Handle_ForATicker_PicksTheMostRecentlyUpdatedThesis()
    {
        var older = new InvestmentThesis { UserId = UserId, Ticker = "MU", ThesisText = "Old view.", UpdatedAt = DateTimeOffset.UtcNow.AddDays(-30) };
        var newer = new InvestmentThesis { UserId = UserId, Ticker = "MU", ThesisText = "New view.", UpdatedAt = DateTimeOffset.UtcNow.AddDays(-1) };
        var theses = new FakeThesisRepository();
        theses.Theses.AddRange([older, newer]);
        var handler = new GetResearchContextQueryHandler(theses);

        var packet = await handler.Handle(Query(ticker: "MU"), CancellationToken.None);

        packet.Thesis!.Id.Should().Be(newer.Id);
    }

    [Fact]
    public async Task Handle_TruncatesALongThesisSummary()
    {
        var thesis = new InvestmentThesis { UserId = UserId, Ticker = "MU", ThesisText = new string('a', 600) };
        var theses = new FakeThesisRepository();
        theses.Theses.Add(thesis);
        var handler = new GetResearchContextQueryHandler(theses);

        var packet = await handler.Handle(Query(thesisId: thesis.Id), CancellationToken.None);

        packet.Thesis!.Summary.Should().Be(new string('a', 500) + "…");
    }
}
