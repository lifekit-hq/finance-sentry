namespace FinanceSentry.Tests.Integration.Events;

using FinanceSentry.Integration;
using FinanceSentry.Modules.Companion.Application.Services;
using FinanceSentry.Modules.Companion.Domain;
using FinanceSentry.Modules.Companion.Infrastructure.Persistence;
using FinanceSentry.Modules.Companion.Infrastructure.Persistence.Repositories;
using FinanceSentry.Modules.Events.Application.Commands;
using FinanceSentry.Modules.Events.Infrastructure.Persistence;
using FinanceSentry.Modules.Events.Infrastructure.Persistence.Repositories;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Xunit;

/// <summary>
/// Issue #1561: a verdict recorded with an ack is one Postgres transaction over both modules' tables. A trigger refuses
/// each of the two writes in turn, and the other write must not survive it.
/// </summary>
[Trait("Category", "Integration")]
public sealed class EventVerdictAcknowledgeTests : IAsyncLifetime
{
    private readonly Guid _user = Guid.NewGuid();
    private readonly CompanionEvent _event;
    private TestDatabase? _database;

    public EventVerdictAcknowledgeTests()
    {
        _event = new CompanionEvent
        {
            UserId = _user,
            Kind = CompanionEventKind.NewsCluster,
            Subject = "MU",
            Severity = "warning",
            Summary = "s",
            DedupKey = "alert:ack-verdict",
            SourceModule = "alerts",
            OccurredAt = DateTimeOffset.UtcNow,
        };
    }

    public async Task InitializeAsync()
    {
        _database = await PostgresServer.Postgres16.CreateDatabaseAsync();

        await using var companion = CompanionContext();
        await companion.Database.EnsureCreatedAsync();
        await using var events = EventsContext();
        // EnsureCreated does nothing once the database holds any table, so the second context creates its own.
        await events.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();

        companion.Events.Add(_event);
        await companion.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    private CompanionDbContext CompanionContext() =>
        new(new DbContextOptionsBuilder<CompanionDbContext>().UseNpgsql(_database!.ConnectionString).Options,
            new FixedCurrentUser(_user));

    private EventsDbContext EventsContext() =>
        new(new DbContextOptionsBuilder<EventsDbContext>().UseNpgsql(_database!.ConnectionString).Options,
            new FixedCurrentUser(_user));

    private async Task<bool> RecordAsync(bool acknowledge)
    {
        await using var companion = CompanionContext();
        await using var events = EventsContext();
        var handler = new RecordEventVerdictCommandHandler(
            new EventsDeliveryAdapter(new OutboxDeliveryReader(new CompanionEventRepository(companion), new MaterialityPolicy())),
            new EventsDeliveryAcknowledgerAdapter(new OutboxAcknowledger(new FixedCurrentUser(_user))),
            new EventVerdictRepository(events));
        return await handler.Handle(
            new RecordEventVerdictCommand(_user, _event.Id, "Priced in.", Notified: true, acknowledge), default);
    }

    private async Task<(int Verdicts, EventDisposition Disposition)> StateAsync()
    {
        await using var companion = CompanionContext();
        await using var events = EventsContext();
        return (
            await events.Verdicts.CountAsync(v => v.CompanionEventId == _event.Id),
            (await companion.Events.AsNoTracking().SingleAsync(e => e.Id == _event.Id)).Disposition);
    }

    private async Task RefuseAsync(string operation, string table)
    {
        await using var connection = new NpgsqlConnection(_database!.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            $"""
            CREATE FUNCTION public.refuse_write() RETURNS trigger LANGUAGE plpgsql
                AS $$ BEGIN RAISE EXCEPTION 'write refused by the test'; END $$;
            CREATE TRIGGER refuse_write BEFORE {operation} ON {table}
                FOR EACH ROW EXECUTE FUNCTION public.refuse_write();
            """,
            connection);
        await command.ExecuteNonQueryAsync();
    }

    [DockerRequiredFact]
    public async Task The_verdict_and_the_ack_land_together()
    {
        (await RecordAsync(acknowledge: true)).Should().BeTrue();

        (await StateAsync()).Should().Be((1, EventDisposition.Delivered));
    }

    [DockerRequiredFact]
    public async Task Without_acknowledge_only_the_verdict_is_written()
    {
        (await RecordAsync(acknowledge: false)).Should().BeTrue();

        (await StateAsync()).Should().Be((1, EventDisposition.Pending));
    }

    [DockerRequiredFact]
    public async Task A_refused_ack_leaves_no_verdict()
    {
        await RefuseAsync("UPDATE", "companion.companion_events");

        var act = () => RecordAsync(acknowledge: true);

        await act.Should().ThrowAsync<PostgresException>().WithMessage("*write refused by the test*");
        (await StateAsync()).Should().Be((0, EventDisposition.Pending));
    }

    [DockerRequiredFact]
    public async Task A_refused_verdict_leaves_the_event_unacknowledged()
    {
        await RefuseAsync("INSERT", "events.event_verdicts");

        var act = () => RecordAsync(acknowledge: true);

        await act.Should().ThrowAsync<PostgresException>().WithMessage("*write refused by the test*");
        (await StateAsync()).Should().Be((0, EventDisposition.Pending));
    }
}
