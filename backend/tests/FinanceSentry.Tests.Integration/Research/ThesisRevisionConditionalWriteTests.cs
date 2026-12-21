namespace FinanceSentry.Tests.Integration.Research;

using FinanceSentry.Core.Auditing;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Commands;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Exceptions;
using FinanceSentry.Modules.Research.Domain.Repositories;
using FinanceSentry.Modules.Research.Domain.Revisions;
using FinanceSentry.Modules.Research.Infrastructure.Persistence;
using FinanceSentry.Modules.Research.Infrastructure.Persistence.Repositories;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

/// <summary>
/// The daily expiry job and the expiry branch of a decision mark a thesis revision Expired only while it is still
/// Pending. Both read the row before they write, so a decision that lands in between, whose thesis change has already
/// been applied, must not be overwritten as expired. Each race test lets the expiring writer read the row, lands the
/// decision on another connection, then lets the writer continue. Real Postgres is required: the guard is the WHERE
/// clause of an <c>ExecuteUpdate</c>.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ThesisRevisionConditionalWriteTests : IAsyncLifetime
{
    private readonly Guid _user = Guid.NewGuid();
    private TestDatabase? _database;

    public async Task InitializeAsync()
    {
        _database = await PostgresServer.Postgres16.CreateDatabaseAsync();

        await using var setup = CreateContext();
        await setup.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    // Null acts as the expiry job: no person in scope.
    private ResearchDbContext CreateContext(Guid? actingUser = null) =>
        new(new DbContextOptionsBuilder<ResearchDbContext>().UseNpgsql(_database!.ConnectionString).Options,
            new FixedCurrentUser(actingUser));

    private async Task<InvestmentThesis> SeedThesisAsync()
    {
        var thesis = new InvestmentThesis { UserId = _user, Ticker = "CBRS", ThesisText = "CBRS compounds." };
        await using var seed = CreateContext();
        seed.Theses.Add(thesis);
        await seed.SaveChangesAsync();
        return thesis;
    }

    private async Task<ThesisRevision> SeedRevisionAsync(Guid userId, Guid thesisId, DateTimeOffset expiresAt)
    {
        var revision = new ThesisRevision
        {
            UserId = userId,
            Kind = ThesisRevisionKind.NarrativeUpdate,
            ProposedBy = ThesisEventOrigin.Ledger,
            SubjectType = ThesisSubjectType.Thesis,
            SubjectId = thesisId,
            Ticker = "CBRS",
            Proposed = new ThesisRevisionContent(ThesisText: "Narrowed to the data-centre business."),
            Rationale = "The 10-Q moved most revenue to data centres.",
            Evidence = new ThesisEvidenceRefs(FilingAccessions: ["0001-26-1"]),
            ExpiresAt = expiresAt,
        };
        await using var seed = CreateContext();
        seed.ThesisRevisions.Add(revision);
        await seed.SaveChangesAsync();
        return revision;
    }

    private async Task<ThesisRevision> RowAsync(Guid userId, Guid id)
    {
        await using var ctx = CreateContext(userId);
        return await ctx.ThesisRevisions.AsNoTracking().SingleAsync(r => r.Id == id);
    }

    // The owner's confirm through the real handler on Postgres. Saving the thesis is SaveThesisCommand's own work, so a
    // stand-in answers with the saved thesis, which the revision records as its result.
    private async Task ConfirmAsync(InvestmentThesis thesis, Guid revisionId)
    {
        await using var ctx = CreateContext(_user);
        var save = new Mock<ICommandHandler<SaveThesisCommand, ThesisDto>>();
        save.Setup(h => h.Handle(It.IsAny<SaveThesisCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SaveThesisCommand c, CancellationToken _) => new ThesisDto(
                thesis.Id, thesis.Ticker, c.ThesisText, [], [], [], thesis.CreatedAt, DateTimeOffset.UtcNow, null, null));
        var owner = new Mock<IAuditActor>();
        owner.SetupGet(a => a.Kind).Returns(AuditActorKind.OwnerSession);

        await new DecideThesisRevisionCommandHandler(
                new ThesisRevisionRepository(ctx),
                new ThesisRepository(ctx),
                Mock.Of<ICommandHandler<PromoteCandidateCommand, PromoteCandidateResult>>(MockBehavior.Strict),
                save.Object,
                Mock.Of<ICommandHandler<DeleteThesisCommand, bool>>(MockBehavior.Strict),
                Mock.Of<ICommandHandler<DismissThesisBreakCommand, DismissThesisBreakResult>>(MockBehavior.Strict),
                Mock.Of<IThesisEventRecorder>(MockBehavior.Strict),
                owner.Object)
            .Handle(new DecideThesisRevisionCommand(_user, revisionId, ThesisRevisionVerdict.Confirm, "Agreed."), default);
    }

    [DockerRequiredFact]
    public async Task The_expiry_job_leaves_a_revision_confirmed_after_it_listed_it()
    {
        var thesis = await SeedThesisAsync();
        var seeded = await SeedRevisionAsync(_user, thesis.Id, DateTimeOffset.UtcNow.AddDays(14));
        // The job's clock reading is past the expiry and the decision's is before it: the race window, held open.
        var asOf = DateTimeOffset.UtcNow.AddDays(15);
        await using var job = CreateContext();
        var real = new ThesisRevisionRepository(job);
        var paused = new Mock<IThesisRevisionRepository>(MockBehavior.Strict);
        paused.Setup(r => r.ListExpiredUnscopedAsync(asOf, It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                var listed = await real.ListExpiredUnscopedAsync(asOf);
                listed.Should().ContainSingle(r => r.Id == seeded.Id);
                await ConfirmAsync(thesis, seeded.Id);
                return listed;
            });
        paused.Setup(r => r.TryExpireUnscopedAsync(_user, seeded.Id, It.IsAny<CancellationToken>()))
            .Returns((Guid user, Guid id, CancellationToken ct) => real.TryExpireUnscopedAsync(user, id, ct));

        var count = await new ExpireThesisRevisionsCommandHandler(paused.Object)
            .Handle(new ExpireThesisRevisionsCommand(asOf), default);

        count.Should().Be(0);
        var row = await RowAsync(_user, seeded.Id);
        row.Status.Should().Be(ThesisRevisionStatus.Confirmed);
        row.DecisionNote.Should().Be("Agreed.");
        row.DecidedAt.Should().NotBeNull();
        row.ResultThesisId.Should().Be(thesis.Id);
    }

    [DockerRequiredFact]
    public async Task A_late_decision_does_not_expire_a_revision_confirmed_after_it_read_it()
    {
        var thesis = await SeedThesisAsync();
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
        var seeded = await SeedRevisionAsync(_user, thesis.Id, expiresAt);
        // The competing decision read the clock just before the expiry and commits its claim now, after the late
        // decision has read the row as Pending: the same conditional write DecideThesisRevisionCommand issues.
        var decidedAt = expiresAt.AddSeconds(-1);
        await using var ctx = CreateContext(_user);
        var real = new ThesisRevisionRepository(ctx);
        var paused = new Mock<IThesisRevisionRepository>(MockBehavior.Strict);
        paused.Setup(r => r.GetAsync(_user, seeded.Id, It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                var read = await real.GetAsync(_user, seeded.Id);
                read!.Status.Should().Be(ThesisRevisionStatus.Pending);
                await using var other = CreateContext(_user);
                (await new ThesisRevisionRepository(other).TryClaimAsync(
                    _user, seeded.Id, ThesisRevisionStatus.Confirmed, "Agreed.", decidedAt)).Should().BeTrue();
                return read;
            });
        paused.Setup(r => r.TryExpireUnscopedAsync(_user, seeded.Id, It.IsAny<CancellationToken>()))
            .Returns((Guid user, Guid id, CancellationToken ct) => real.TryExpireUnscopedAsync(user, id, ct));
        var owner = new Mock<IAuditActor>();
        owner.SetupGet(a => a.Kind).Returns(AuditActorKind.OwnerSession);
        var handler = new DecideThesisRevisionCommandHandler(
            paused.Object,
            new ThesisRepository(ctx),
            Mock.Of<ICommandHandler<PromoteCandidateCommand, PromoteCandidateResult>>(MockBehavior.Strict),
            Mock.Of<ICommandHandler<SaveThesisCommand, ThesisDto>>(MockBehavior.Strict),
            Mock.Of<ICommandHandler<DeleteThesisCommand, bool>>(MockBehavior.Strict),
                Mock.Of<ICommandHandler<DismissThesisBreakCommand, DismissThesisBreakResult>>(MockBehavior.Strict),
            Mock.Of<IThesisEventRecorder>(MockBehavior.Strict),
            owner.Object);

        var act = () => handler.Handle(
            new DecideThesisRevisionCommand(_user, seeded.Id, ThesisRevisionVerdict.Reject, "Too late now."), default);

        await act.Should().ThrowAsync<ThesisRevisionNotPendingException>();
        var row = await RowAsync(_user, seeded.Id);
        row.Status.Should().Be(ThesisRevisionStatus.Confirmed);
        row.DecisionNote.Should().Be("Agreed.");
        // Postgres keeps microseconds; DateTimeOffset carries 100 ns ticks.
        row.DecidedAt.Should().BeCloseTo(decidedAt, TimeSpan.FromMilliseconds(1));
    }

    [DockerRequiredFact]
    public async Task The_expiry_job_expires_every_users_overdue_revision_once_with_no_person_in_scope()
    {
        var otherUser = Guid.NewGuid();
        var mine = await SeedRevisionAsync(_user, Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(-1));
        var theirs = await SeedRevisionAsync(otherUser, Guid.NewGuid(), DateTimeOffset.UtcNow.AddDays(-2));

        async Task<int> ExpireAsync()
        {
            await using var job = CreateContext();
            return await new ExpireThesisRevisionsCommandHandler(new ThesisRevisionRepository(job))
                .Handle(new ExpireThesisRevisionsCommand(DateTimeOffset.UtcNow), default);
        }

        (await ExpireAsync()).Should().Be(2);
        (await ExpireAsync()).Should().Be(0);

        (await RowAsync(_user, mine.Id)).Status.Should().Be(ThesisRevisionStatus.Expired);
        (await RowAsync(otherUser, theirs.Id)).Status.Should().Be(ThesisRevisionStatus.Expired);
    }
}
