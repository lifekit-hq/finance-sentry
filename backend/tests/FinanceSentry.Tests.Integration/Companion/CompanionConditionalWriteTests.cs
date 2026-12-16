namespace FinanceSentry.Tests.Integration.Companion;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Companion.Application.Services;
using FinanceSentry.Modules.Companion.Domain;
using FinanceSentry.Modules.Companion.Domain.Repositories;
using FinanceSentry.Modules.Companion.Infrastructure.Jobs;
using FinanceSentry.Modules.Companion.Infrastructure.Persistence;
using FinanceSentry.Modules.Companion.Infrastructure.Persistence.Repositories;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

/// <summary>
/// Issue #1561: an ack that lands after a job read the event is never overwritten and the event is not woken again.
/// Each test lands the ack, on its own connection, at the point between the job's read and its write. Real Postgres
/// is required: the guard is the WHERE clause of an <c>ExecuteUpdate</c>.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CompanionConditionalWriteTests : IAsyncLifetime
{
    private readonly Guid _user = Guid.NewGuid();
    private readonly MaterialityPolicy _policy = new();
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

    // Null acts as a job: no person in scope.
    private CompanionDbContext CreateContext(Guid? actingUser = null) =>
        new(new DbContextOptionsBuilder<CompanionDbContext>().UseNpgsql(_database!.ConnectionString).Options,
            new FixedCurrentUser(actingUser));

    private async Task<CompanionEvent> SeedAsync(
        EventDisposition disposition = EventDisposition.Pending,
        CompanionEventKind kind = CompanionEventKind.NewsCluster,
        TimeSpan? age = null)
    {
        var evt = new CompanionEvent
        {
            UserId = _user,
            Kind = kind,
            Subject = "MU",
            Severity = "warning",
            Summary = "s",
            DedupKey = _policy.AlertDedupKey(Guid.NewGuid()),
            SourceModule = "alerts",
            Disposition = disposition,
            OccurredAt = DateTimeOffset.UtcNow - (age ?? TimeSpan.FromMinutes(5)),
        };
        await using var ctx = CreateContext();
        ctx.Events.Add(evt);
        await ctx.SaveChangesAsync();
        return evt;
    }

    private async Task AckAsync(Guid id)
    {
        await using var ctx = CreateContext(_user);
        (await new CompanionEventRepository(ctx).MarkDeliveredAsync(_user, [id])).Should().Be(1);
    }

    private async Task<CompanionEvent> RowAsync(Guid id)
    {
        await using var ctx = CreateContext(_user);
        return await ctx.Events.AsNoTracking().SingleAsync(e => e.Id == id);
    }

    private async Task<List<Guid>> DispatchAsync(Func<CompanionEvent, Task<WakeResult>> wake)
    {
        var woken = new List<Guid>();
        var dispatcher = new Mock<IAgentWakeDispatcher>();
        dispatcher.Setup(d => d.WakeAsync(It.IsAny<CompanionEvent>(), It.IsAny<CancellationToken>()))
            .Returns<CompanionEvent, CancellationToken>((evt, _) =>
            {
                woken.Add(evt.Id);
                return wake(evt);
            });

        var settings = new Mock<INotificationSettingRepository>();
        settings.Setup(s => s.GetOrDefaultUnscopedAsync(_user, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CompanionNotificationSetting { UserId = _user, Mode = NotificationMode.Realtime, MaxProactivePerHour = 10 });

        var authorization = new Mock<IUserAuthorizationChecker>();
        authorization.Setup(a => a.IsAuthorizedAsync(_user, AuthPolicies.RequireAiUse, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var reconciler = new Mock<ISyncFailureReconciler>();
        reconciler.Setup(r => r.ReconcileAsync(It.IsAny<IReadOnlyList<CompanionEvent>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<CompanionEvent> events, CancellationToken _) => events);

        await using var ctx = CreateContext();
        await new CompanionDispatchJob(
            new CompanionEventRepository(ctx), reconciler.Object, settings.Object, dispatcher.Object, authorization.Object,
            Options.Create(new CompanionOptions { MaxDispatchAttempts = 1 }), NullLogger<CompanionDispatchJob>.Instance)
            .ExecuteAsync();
        return woken;
    }

    [DockerRequiredFact]
    public async Task An_event_nobody_acks_is_marked_dispatched()
    {
        var evt = await SeedAsync();

        await DispatchAsync(_ => Task.FromResult(WakeResult.Sent));

        var row = await RowAsync(evt.Id);
        row.Disposition.Should().Be(EventDisposition.Dispatched);
        row.DispatchedAt.Should().NotBeNull();
    }

    [DockerRequiredFact]
    public async Task An_ack_during_a_successful_wake_is_kept_and_the_wake_still_counts()
    {
        var evt = await SeedAsync();

        await DispatchAsync(async e =>
        {
            await AckAsync(e.Id);
            return WakeResult.Sent;
        });
        var second = await DispatchAsync(_ => Task.FromResult(WakeResult.Sent));

        var row = await RowAsync(evt.Id);
        row.Disposition.Should().Be(EventDisposition.Delivered);
        row.DeliveredAt.Should().NotBeNull();
        row.DispatchedAt.Should().NotBeNull("the hourly cap counts wakes by DispatchedAt");
        second.Should().BeEmpty();
    }

    [DockerRequiredFact]
    public async Task An_ack_during_a_failing_wake_is_not_turned_into_a_failure()
    {
        var evt = await SeedAsync();

        await DispatchAsync(async e =>
        {
            await AckAsync(e.Id);
            return WakeResult.Failed;
        });

        var row = await RowAsync(evt.Id);
        row.Disposition.Should().Be(EventDisposition.Delivered);
        row.Attempts.Should().Be(0);
        row.LastError.Should().BeNull();
    }

    [DockerRequiredFact]
    public async Task An_event_acked_while_an_earlier_one_in_the_batch_was_waking_is_not_woken()
    {
        var first = await SeedAsync(age: TimeSpan.FromMinutes(10));
        var second = await SeedAsync(age: TimeSpan.FromMinutes(5));

        var woken = await DispatchAsync(async e =>
        {
            if (e.Id == first.Id)
                await AckAsync(second.Id);
            return WakeResult.Sent;
        });

        woken.Should().Equal(first.Id);
        (await RowAsync(second.Id)).Disposition.Should().Be(EventDisposition.Delivered);
    }

    [DockerRequiredFact]
    public async Task A_conditional_write_from_a_stale_read_writes_nothing()
    {
        var seeded = await SeedAsync(EventDisposition.DeferredQuietHours);
        await using var ctx = CreateContext();
        var repository = new CompanionEventRepository(ctx);
        var read = (await repository.ListRealtimePendingUnscopedAsync(10)).Should().ContainSingle().Subject;

        await AckAsync(seeded.Id);
        read.Disposition = EventDisposition.SuppressedByRateLimit;

        (await repository.TryUpdateUnscopedAsync(read, EventDisposition.DeferredQuietHours)).Should().BeFalse();
        // A tracked read would flush the stale row here.
        await ctx.SaveChangesAsync();
        (await RowAsync(seeded.Id)).Disposition.Should().Be(EventDisposition.Delivered);
    }

    [DockerRequiredFact]
    public async Task An_ack_while_the_reconciler_checks_alerts_is_not_expired()
    {
        var evt = await SeedAsync(kind: CompanionEventKind.SyncFailure);

        var kept = await ReconcileAsync(evt.Id, alertStillOpen: false);

        kept.Should().BeEmpty();
        (await RowAsync(evt.Id)).Disposition.Should().Be(EventDisposition.Delivered);
    }

    [DockerRequiredFact]
    public async Task An_ack_while_the_reconciler_checks_alerts_is_not_promoted_back_to_pending()
    {
        var evt = await SeedAsync(EventDisposition.HeldForDigest, CompanionEventKind.SyncFailure, TimeSpan.FromDays(60));

        var kept = await ReconcileAsync(evt.Id, alertStillOpen: true);

        kept.Should().BeEmpty();
        (await RowAsync(evt.Id)).Disposition.Should().Be(EventDisposition.Delivered);
    }

    private async Task<IReadOnlyList<CompanionEvent>> ReconcileAsync(Guid ackedId, bool alertStillOpen)
    {
        await using var ctx = CreateContext();
        var repository = new CompanionEventRepository(ctx);
        await using var read = CreateContext(_user);
        var candidates = await read.Events.AsNoTracking().ToListAsync();

        var alerts = new Mock<IMaterialAlertReader>();
        alerts.Setup(a => a.GetOpenIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .Returns<IReadOnlyCollection<Guid>, CancellationToken>(async (ids, _) =>
            {
                await AckAsync(ackedId);
                return alertStillOpen ? ids.ToHashSet() : [];
            });

        var settings = new Mock<INotificationSettingRepository>();
        settings.Setup(s => s.GetOrDefaultUnscopedAsync(_user, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CompanionNotificationSetting { UserId = _user, Mode = NotificationMode.Realtime, MaxProactivePerHour = 10 });

        return await new SyncFailureReconciler(alerts.Object, settings.Object, repository, _policy).ReconcileAsync(candidates);
    }
}
