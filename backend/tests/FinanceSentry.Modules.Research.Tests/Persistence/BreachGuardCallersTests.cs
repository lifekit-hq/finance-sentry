namespace FinanceSentry.Modules.Research.Tests.Persistence;

using FinanceSentry.Core.Auditing;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research.Application.Commands;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Exceptions;
using FinanceSentry.Modules.Research.Domain.Opportunity;
using FinanceSentry.Modules.Research.Domain.Revisions;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;
using FinanceSentry.Modules.Research.Infrastructure.Persistence;
using FinanceSentry.Modules.Research.Infrastructure.Persistence.Repositories;
using FinanceSentry.Modules.Research.Tests.Opportunity;
using FinanceSentry.Modules.Research.Tests.ThesisRevisions;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

/// <summary>
/// #1571 (bug 4): the save-time breach guard lives in the shared <see cref="SaveThesisCommandHandler"/>, so the
/// candidate-promotion and revision-confirmation callers must inherit it. These run both callers over the REAL
/// save handler (their own tests mock it) and pin that a refusal leaves their state untouched. A revert restores
/// triggers exactly as a save writes them, so it runs the same gate through the shared check.
/// </summary>
public sealed class BreachGuardCallersTests
{
    private const string Ticker = "MU";

    private static readonly Guid UserId = Guid.NewGuid();

    private static readonly ThesisInvalidationTrigger RevenueFalling = new(
        ThesisMetric.RevenueYoy, ThesisTriggerDirection.LessThan, 0m, ConsecutivePeriods: 1);

    private static readonly ThesisInvalidationTrigger Holding = RevenueFalling with { Threshold = -0.20m };

    private static readonly IReadOnlyList<FundamentalFact> RevenueDownFivePercent =
    [
        new(Ticker, FundamentalMath.RevenueConcept, "Revenues", "USD", 95m, new DateOnly(2026, 3, 31), "Q1", 2026, "10-Q"),
        new(Ticker, FundamentalMath.RevenueConcept, "Revenues", "USD", 100m, new DateOnly(2025, 3, 31), "Q1", 2025, "10-Q"),
    ];

    private static SaveThesisCommandHandler RealSave(ResearchDbContext ctx)
        => new(
            new ThesisRepository(ctx),
            new RecordingThesisEventRecorder(),
            new ResearchWriteScope(ctx),
            new ThesisOriginReader(new InMemoryThesisEventRepository()),
            LiveThesisTriggerEvaluators.Over(RevenueDownFivePercent),
            NullLogger<SaveThesisCommandHandler>.Instance);

    [Fact]
    public async Task Promote_WithATriggerAlreadyInBreach_IsRefused_AndTheCandidateStaysActive()
    {
        await using var fixture = await ThesisSqliteFixture.CreateAsync();
        await using var ctx = fixture.CreateContext(UserId);
        var candidates = new FakeCandidateRepository();
        var candidate = new OpportunityCandidate
        {
            UserId = UserId,
            Ticker = Ticker,
            Source = CandidateSource.User,
            Status = CandidateStatus.Active,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(30),
        };
        candidates.Candidates.Add(candidate);
        var promote = new PromoteCandidateCommandHandler(
            candidates,
            new FakeCandidateScoreRepository(),
            new FakeRiskPolicyGate(new RiskGateVerdict(RiskGateDecision.Allowed, null, null, null, null, "ok")),
            new RecordingRadarSignalWriter(),
            new RecordingThesisEventRecorder(),
            new InlineResearchWriteScope(),
            RealSave(ctx),
            Options.Create(new OpportunityOptions()));

        var act = () => promote.Handle(
            new PromoteCandidateCommand(UserId, candidate.Id, Triggers: [RevenueFalling]), CancellationToken.None);

        (await act.Should().ThrowAsync<ThesisTriggerAlreadyBreachedException>())
            .Which.ErrorCode.Should().Be("THESIS_TRIGGER_ALREADY_BREACHED");
        candidate.Status.Should().Be(CandidateStatus.Active);
        candidate.PromotedThesisId.Should().BeNull();
        (await new ThesisRepository(ctx).FindByTickerAsync(UserId, Ticker, CancellationToken.None)).Should().BeEmpty();
    }

    [Fact]
    public async Task ConfirmTriggerChange_ToATriggerAlreadyInBreach_IsRefused_AndTheRevisionStaysPending()
    {
        await using var fixture = await ThesisSqliteFixture.CreateAsync();
        await using var ctx = fixture.CreateContext(UserId);
        var repo = new ThesisRepository(ctx);
        var thesis = new InvestmentThesis
        {
            UserId = UserId,
            Ticker = Ticker,
            ThesisText = "Memory pricing holds through the cycle.",
            InvalidationTriggers = [Holding],
        };
        await repo.UpsertAsync(thesis, CancellationToken.None);

        var revisions = new InMemoryThesisRevisionRepository();
        var revision = new ThesisRevision
        {
            UserId = UserId,
            Kind = ThesisRevisionKind.TriggerChange,
            ProposedBy = ThesisEventOrigin.Ledger,
            SubjectType = ThesisSubjectType.Thesis,
            SubjectId = thesis.Id,
            Ticker = Ticker,
            Rationale = "Tighten the revenue line.",
            Proposed = new ThesisRevisionContent(InvalidationTriggers: [RevenueFalling]),
            Evidence = new ThesisEvidenceRefs(),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(10),
        };
        revisions.Rows.Add(revision);

        var audit = new Mock<IAuditActor>();
        audit.SetupGet(a => a.Kind).Returns(AuditActorKind.OwnerSession);
        var decide = new DecideThesisRevisionCommandHandler(
            revisions,
            repo,
            Mock.Of<ICommandHandler<PromoteCandidateCommand, PromoteCandidateResult>>(),
            RealSave(ctx),
            Mock.Of<ICommandHandler<DeleteThesisCommand, bool>>(),
            Mock.Of<ICommandHandler<DismissThesisBreakCommand, DismissThesisBreakResult>>(),
            Mock.Of<IThesisEventRecorder>(),
            audit.Object);

        var act = () => decide.Handle(
            new DecideThesisRevisionCommand(UserId, revision.Id, ThesisRevisionVerdict.Confirm, "ok", false),
            CancellationToken.None);

        await act.Should().ThrowAsync<ThesisTriggerAlreadyBreachedException>();
        revision.Status.Should().Be(ThesisRevisionStatus.Pending, "a refused confirm releases its claim");
        var stored = await repo.FindAsync(UserId, thesis.Id, CancellationToken.None);
        stored!.InvalidationTriggers.Should().Equal(Holding);
    }

    [Fact]
    public async Task Revert_ToATriggerAlreadyInBreach_IsRefused_AndTheThesisAndJournalStayAsTheyWere()
    {
        // The owner saved the revenue line at 0%, it breached, they loosened it to -20% (the revision), and now
        // revert: the restored 0% trigger is already in breach, so the next monitor run would break the thesis
        // on a condition the owner never watched it cross. The same save would be refused.
        await using var fixture = await ThesisSqliteFixture.CreateAsync();
        await using var ctx = fixture.CreateContext(UserId);
        var repo = new ThesisRepository(ctx);
        var thesis = await SeedAsync(repo, Holding);
        var journal = new InMemoryThesisEventRepository();
        var revision = LoosenedRevision(thesis, RevenueFalling, Holding);
        journal.Rows.Add(revision);

        var act = () => RealRevert(ctx, journal).Handle(
            new RevertThesisRevisionCommand(UserId, revision.Id), CancellationToken.None);

        (await act.Should().ThrowAsync<ThesisTriggerAlreadyBreachedException>())
            .Which.ErrorCode.Should().Be("THESIS_TRIGGER_ALREADY_BREACHED");
        (await repo.FindAsync(UserId, thesis.Id, CancellationToken.None))!
            .InvalidationTriggers.Should().Equal(Holding);
        journal.Rows.Should().ContainSingle("a refused revert journals nothing");
    }

    [Fact]
    public async Task Revert_ToATriggerThatStillHolds_IsApplied()
    {
        await using var fixture = await ThesisSqliteFixture.CreateAsync();
        await using var ctx = fixture.CreateContext(UserId);
        var repo = new ThesisRepository(ctx);
        var tighter = Holding with { Threshold = -0.10m };
        var thesis = await SeedAsync(repo, tighter);
        var journal = new InMemoryThesisEventRepository();
        var revision = LoosenedRevision(thesis, Holding, tighter);
        journal.Rows.Add(revision);

        var result = await RealRevert(ctx, journal).Handle(
            new RevertThesisRevisionCommand(UserId, revision.Id), CancellationToken.None);

        result.Outcome.Should().Be(RevertOutcome.Reverted);
        (await repo.FindAsync(UserId, thesis.Id, CancellationToken.None))!
            .InvalidationTriggers.Should().Equal(Holding);
    }

    private static async Task<InvestmentThesis> SeedAsync(ThesisRepository repo, ThesisInvalidationTrigger trigger)
    {
        var thesis = new InvestmentThesis
        {
            UserId = UserId,
            Ticker = Ticker,
            ThesisText = "Memory pricing holds through the cycle.",
            InvalidationTriggers = [trigger],
        };
        await repo.UpsertAsync(thesis, CancellationToken.None);
        return thesis;
    }

    private static ThesisEvent LoosenedRevision(
        InvestmentThesis thesis, ThesisInvalidationTrigger before, ThesisInvalidationTrigger after)
    {
        var current = ThesisVersion.Of(thesis);
        return new ThesisEvent
        {
            UserId = UserId,
            SubjectType = ThesisSubjectType.Thesis,
            SubjectId = thesis.Id,
            Ticker = Ticker,
            EventType = ThesisEventType.Revised,
            Audit = new ThesisAudit(
                current with { InvalidationTriggers = [before] },
                current with { InvalidationTriggers = [after] },
                Rationale: null,
                Evidence: null),
        };
    }

    private static RevertThesisRevisionCommandHandler RealRevert(
        ResearchDbContext ctx, InMemoryThesisEventRepository journal)
        => new(
            new ThesisRepository(ctx),
            journal,
            new RecordingThesisEventRecorder(),
            new ResearchWriteScope(ctx),
            LiveThesisTriggerEvaluators.Over(RevenueDownFivePercent),
            NullLogger<RevertThesisRevisionCommandHandler>.Instance);
}
