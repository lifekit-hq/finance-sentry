namespace FinanceSentry.Modules.Research.Tests.ThesisMonitor;

using FinanceSentry.Modules.Research.Application.Commands;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Exceptions;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;
using FinanceSentry.Modules.Research.Tests.Persistence;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

public partial class RunThesisMonitorHandlerTests
{
    // Owner ruling 2026-12-07 (#1612): a break the owner confirmed invalid is not raised again on unchanged evidence.
    [Fact]
    public async Task ABreakTheOwnerRuledInvalid_IsNotRaisedAgain_OnUnchangedEvidence_ButIsWhenTheEvidenceChanges()
    {
        var breaching = new List<FundamentalFact>
        {
            Fact("GrossProfit", 30m, 2026, "Q2", new DateOnly(2026, 5, 31)),
            Fact("Revenue", 100m, 2026, "Q2", new DateOnly(2026, 5, 31)),
        };
        var trigger = new ThesisInvalidationTrigger(ThesisMetric.GrossMargin, "lessThan", 0.35m, ConsecutivePeriods: 1);
        var thesis = Thesis([trigger]);
        var repo = new FakeThesisRepository([thesis]);
        var alerts = new FakeAlertGeneratorService();
        var journal = new InMemoryThesisEventRepository();

        await BuildHandler(repo, new StubFundamentalsService(breaching), alerts, journal: journal)
            .Handle(new RunThesisMonitorCommand(UserId), CancellationToken.None);
        thesis.BrokenAt.Should().NotBeNull();
        alerts.GenerateCalls.Should().Be(1);

        var recorder = new ThesisEventRecorder(
            journal, new FakeMarketDataService(), FixedCoinSymbolReader.None, NullLogger<ThesisEventRecorder>.Instance);
        var dismissed = await new DismissThesisBreakCommandHandler(repo, recorder, alerts).Handle(
            new DismissThesisBreakCommand(UserId, thesis.Id, "Not a break: the margin is seasonal."), CancellationToken.None);
        dismissed.DismissedBreak.Should().Be("gross_margin lessThan 0.35 — observed [0.3] over [2026Q2]");
        thesis.BrokenAt.Should().BeNull();

        var again = await BuildHandler(repo, new StubFundamentalsService(breaching), alerts, journal: journal)
            .Handle(new RunThesisMonitorCommand(UserId), CancellationToken.None);

        again.BreaksRaised.Should().Be(0);
        alerts.GenerateCalls.Should().Be(1, "the same trigger on the same evidence raises no new alert");
        thesis.BrokenAt.Should().BeNull();

        var newEvidence = new List<FundamentalFact>
        {
            Fact("GrossProfit", 25m, 2026, "Q3", new DateOnly(2026, 8, 31)),
            Fact("Revenue", 100m, 2026, "Q3", new DateOnly(2026, 8, 31)),
        };
        var changed = await BuildHandler(repo, new StubFundamentalsService(newEvidence), alerts, journal: journal)
            .Handle(new RunThesisMonitorCommand(UserId), CancellationToken.None);

        changed.BreaksRaised.Should().Be(1, "new evidence is a new break");
        alerts.GenerateCalls.Should().Be(2);
        thesis.BrokenReason.Should().Contain("2026Q3");
    }

    [Fact]
    public async Task DismissingABreak_OnAThesisThatIsNotBroken_IsRefused()
    {
        var thesis = Thesis([new ThesisInvalidationTrigger(ThesisMetric.GrossMargin, "lessThan", 0.35m)]);
        var journal = new InMemoryThesisEventRepository();
        var recorder = new ThesisEventRecorder(
            journal, new FakeMarketDataService(), FixedCoinSymbolReader.None, NullLogger<ThesisEventRecorder>.Instance);

        var act = () => new DismissThesisBreakCommandHandler(new FakeThesisRepository([thesis]), recorder, new FakeAlertGeneratorService())
            .Handle(new DismissThesisBreakCommand(UserId, thesis.Id, "Not a break."), CancellationToken.None);

        await act.Should().ThrowAsync<ThesisNotBrokenException>();
        journal.Rows.Should().BeEmpty();
    }
}
