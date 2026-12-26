namespace FinanceSentry.Tests.Integration.Research;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research.Application.Commands;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Exceptions;
using FinanceSentry.Modules.Research.Domain.Recommendations;
using FinanceSentry.Modules.Research.Domain.Repositories;
using FinanceSentry.Modules.Research.Infrastructure.Persistence;
using FinanceSentry.Modules.Research.Infrastructure.Persistence.Repositories;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

/// <summary>
/// Issue #1561: a recommendation leaves Pending once. Each test lets one writer read the row as Pending, lands a
/// competing write on another connection, then lets the first writer continue. Real Postgres is required: the guard is
/// the WHERE clause of an <c>ExecuteUpdate</c>.
/// </summary>
[Trait("Category", "Integration")]
public sealed class RecommendationConditionalWriteTests : IAsyncLifetime
{
    private readonly Guid _user = Guid.NewGuid();
    private readonly List<ThesisEventType> _journal = [];
    private readonly Mock<IThesisEventRecorder> _recorder = new();
    private readonly Mock<ICoinSymbolReader> _coins = new();
    private readonly Mock<IBookFiguresService> _book = new();
    private TestDatabase? _database;

    public async Task InitializeAsync()
    {
        _recorder.Setup(r => r.RecordAsync(
                It.IsAny<Guid>(), It.IsAny<ThesisSubjectType>(), It.IsAny<Guid>(), It.IsAny<string>(),
                It.IsAny<ThesisEventType>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, ThesisSubjectType, Guid, string, ThesisEventType, string?, CancellationToken>(
                (_, _, _, _, type, _, _) => _journal.Add(type));
        _coins.Setup(c => c.ReadAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<string>());
        _book.Setup(b => b.ReadAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookFigures(0m, 0m, 0m, 0m, 0m, [], false, []));

        _database = await PostgresServer.Postgres16.CreateDatabaseAsync();

        await using var setup = CreateContext();
        await setup.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    private ResearchDbContext CreateContext(Guid? actingUser = null) =>
        new(new DbContextOptionsBuilder<ResearchDbContext>().UseNpgsql(_database!.ConnectionString).Options,
            new FixedCurrentUser(actingUser));

    private async Task<Recommendation> SeedAsync(DateTimeOffset? expiresAt = null)
    {
        var recommendation = new Recommendation
        {
            UserId = _user,
            Ticker = "GRAB",
            Action = RecommendationAction.Trim,
            Origin = RecommendationOrigin.Rules,
            TriggerKind = RecommendationTriggerKind.RiskRule,
            TriggerRef = "max_position_weight",
            Rationale = "Over the cap.",
            InvalidationTrigger = "Back under the cap.",
            ExpiresAt = expiresAt ?? DateTimeOffset.UtcNow.AddDays(14),
        };
        await using var ctx = CreateContext();
        ctx.Recommendations.Add(recommendation);
        await ctx.SaveChangesAsync();
        return recommendation;
    }

    private async Task<Recommendation> RowAsync(Guid id)
    {
        await using var ctx = CreateContext(_user);
        return await ctx.Recommendations.AsNoTracking().SingleAsync(r => r.Id == id);
    }

    private async Task DecideAsync(Guid id, RecommendationVerdict verdict, string note)
    {
        await using var ctx = CreateContext(_user);
        await new DecideRecommendationCommandHandler(new RecommendationRepository(ctx), _recorder.Object, _coins.Object, _book.Object)
            .Handle(new DecideRecommendationCommand(_user, id, verdict, note), default);
    }

    private async Task<int> ExpireAsync(DateTimeOffset asOf)
    {
        await using var ctx = CreateContext();
        return await new ExpireRecommendationsCommandHandler(new RecommendationRepository(ctx), _recorder.Object)
            .Handle(new ExpireRecommendationsCommand(asOf), default);
    }

    // A decision whose read of the row has already happened when `between` runs.
    private async Task DecideAfterAsync(Guid id, Func<Task> between)
    {
        await using var ctx = CreateContext(_user);
        var real = new RecommendationRepository(ctx);
        var paused = new Mock<IRecommendationRepository>(MockBehavior.Strict);
        paused.Setup(r => r.GetAsync(_user, id, It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                var read = await real.GetAsync(_user, id);
                await between();
                return read;
            });
        paused.Setup(r => r.TryClaimAsync(
                _user, id, It.IsAny<RecommendationStatus>(), It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
                It.IsAny<RecommendationExecution>(), It.IsAny<CancellationToken>()))
            .Returns((Guid user, Guid row, RecommendationStatus status, string? note, DateTimeOffset at,
                    RecommendationExecution execution, CancellationToken ct)
                => real.TryClaimAsync(user, row, status, note, at, execution, ct));
        paused.Setup(r => r.TryExpireUnscopedAsync(_user, id, It.IsAny<CancellationToken>()))
            .Returns((Guid user, Guid row, CancellationToken ct) => real.TryExpireUnscopedAsync(user, row, ct));

        await new DecideRecommendationCommandHandler(paused.Object, _recorder.Object, _coins.Object, _book.Object)
            .Handle(new DecideRecommendationCommand(_user, id, RecommendationVerdict.Confirm, "first reader"), default);
    }

    [DockerRequiredFact]
    public async Task An_uncontended_decision_is_recorded()
    {
        var seeded = await SeedAsync();

        await DecideAsync(seeded.Id, RecommendationVerdict.Confirm, "placed");

        var row = await RowAsync(seeded.Id);
        row.Status.Should().Be(RecommendationStatus.Confirmed);
        row.DecisionNote.Should().Be("placed");
        row.DecidedAt.Should().NotBeNull();
        row.Execution.Should().Be(RecommendationExecution.Pending);
        _journal.Should().Equal(ThesisEventType.Confirmed);
    }

    [DockerRequiredFact]
    public async Task A_second_decision_that_read_the_row_as_pending_is_refused()
    {
        var seeded = await SeedAsync();

        var act = () => DecideAfterAsync(seeded.Id, () => DecideAsync(seeded.Id, RecommendationVerdict.Reject, "cycle not over"));

        await act.Should().ThrowAsync<RecommendationNotPendingException>();
        var row = await RowAsync(seeded.Id);
        row.Status.Should().Be(RecommendationStatus.Rejected);
        row.DecisionNote.Should().Be("cycle not over");
        _journal.Should().Equal(ThesisEventType.Rejected);
    }

    [DockerRequiredFact]
    public async Task A_decision_that_read_the_row_before_the_expiry_job_expired_it_is_refused()
    {
        var seeded = await SeedAsync();

        var act = () => DecideAfterAsync(seeded.Id, () => ExpireAsync(DateTimeOffset.UtcNow.AddDays(15)));

        await act.Should().ThrowAsync<RecommendationNotPendingException>();
        (await RowAsync(seeded.Id)).Status.Should().Be(RecommendationStatus.Expired);
        _journal.Should().Equal(ThesisEventType.Expired);
    }

    [DockerRequiredFact]
    public async Task The_expiry_job_leaves_a_row_decided_after_it_listed_it()
    {
        var seeded = await SeedAsync();
        await using var ctx = CreateContext();
        var real = new RecommendationRepository(ctx);
        var asOf = DateTimeOffset.UtcNow.AddDays(15);
        var paused = new Mock<IRecommendationRepository>(MockBehavior.Strict);
        paused.Setup(r => r.ListExpiredUnscopedAsync(asOf, It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                var listed = await real.ListExpiredUnscopedAsync(asOf);
                listed.Should().ContainSingle();
                await DecideAsync(seeded.Id, RecommendationVerdict.Confirm, "placed");
                return listed;
            });
        paused.Setup(r => r.TryExpireUnscopedAsync(_user, seeded.Id, It.IsAny<CancellationToken>()))
            .Returns((Guid user, Guid row, CancellationToken ct) => real.TryExpireUnscopedAsync(user, row, ct));

        var count = await new ExpireRecommendationsCommandHandler(paused.Object, _recorder.Object)
            .Handle(new ExpireRecommendationsCommand(asOf), default);

        count.Should().Be(0);
        var row = await RowAsync(seeded.Id);
        row.Status.Should().Be(RecommendationStatus.Confirmed);
        row.DecisionNote.Should().Be("placed");
        _journal.Should().Equal(ThesisEventType.Confirmed);
    }

    [DockerRequiredFact]
    public async Task An_overdue_row_is_expired_and_journalled_once()
    {
        var seeded = await SeedAsync(DateTimeOffset.UtcNow.AddMinutes(-1));

        (await ExpireAsync(DateTimeOffset.UtcNow)).Should().Be(1);
        (await ExpireAsync(DateTimeOffset.UtcNow)).Should().Be(0);

        var row = await RowAsync(seeded.Id);
        row.Status.Should().Be(RecommendationStatus.Expired);
        row.Execution.Should().Be(RecommendationExecution.NotApplicable);
        _journal.Should().Equal(ThesisEventType.Expired);
    }

    [DockerRequiredFact]
    public async Task A_newer_proposal_does_not_supersede_a_row_decided_after_it_was_read()
    {
        var seeded = await SeedAsync();
        await using var ctx = CreateContext();
        var repository = new RecommendationRepository(ctx);
        var existing = (await repository.FindPendingUnscopedAsync(_user, "GRAB"))!;

        await DecideAsync(seeded.Id, RecommendationVerdict.Confirm, "placed");

        var newer = new Recommendation { UserId = _user, Ticker = "GRAB", ExpiresAt = DateTimeOffset.UtcNow.AddDays(14) };
        existing.Status = RecommendationStatus.Superseded;
        existing.DecidedAt = DateTimeOffset.UtcNow;
        existing.SupersededById = newer.Id;
        existing.Execution = RecommendationExecution.NotApplicable;

        var act = () => repository.AddPendingAsync(newer, existing);

        await act.Should().ThrowAsync<RecommendationConflictException>();
        var row = await RowAsync(seeded.Id);
        row.Status.Should().Be(RecommendationStatus.Confirmed);
        row.SupersededById.Should().BeNull();
        await using var read = CreateContext(_user);
        (await read.Recommendations.CountAsync()).Should().Be(1);
    }

    [DockerRequiredFact]
    public async Task A_newer_proposal_supersedes_a_row_that_is_still_pending()
    {
        var seeded = await SeedAsync();
        await using var ctx = CreateContext();
        var repository = new RecommendationRepository(ctx);
        var existing = (await repository.FindPendingUnscopedAsync(_user, "GRAB"))!;
        var newer = new Recommendation { UserId = _user, Ticker = "GRAB", ExpiresAt = DateTimeOffset.UtcNow.AddDays(14) };
        existing.Status = RecommendationStatus.Superseded;
        existing.DecidedAt = DateTimeOffset.UtcNow;
        existing.SupersededById = newer.Id;
        existing.Execution = RecommendationExecution.NotApplicable;

        await repository.AddPendingAsync(newer, existing);

        var row = await RowAsync(seeded.Id);
        row.Status.Should().Be(RecommendationStatus.Superseded);
        row.SupersededById.Should().Be(newer.Id);
        row.DecidedAt.Should().NotBeNull();
        row.Execution.Should().Be(RecommendationExecution.NotApplicable);
        (await RowAsync(newer.Id)).Status.Should().Be(RecommendationStatus.Pending);
    }
}
