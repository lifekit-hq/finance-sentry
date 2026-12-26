namespace FinanceSentry.Tests.Integration.Research;

using FinanceSentry.Modules.Research.Domain.Scoring;
using FinanceSentry.Modules.Research.Infrastructure.Persistence;
using FinanceSentry.Modules.Research.Infrastructure.Persistence.Repositories;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

/// <summary>
/// The daily verdict record against real Postgres: one row per owner, share and UTC day, a second run on the same day
/// replaces the row (a rerun after a late price never doubles it), another day and another owner are separate rows, and the
/// readings survive as jsonb.
/// </summary>
[Trait("Category", "Integration")]
public sealed class VerdictDayPostgresTests : IAsyncLifetime
{
    private static readonly DateOnly Day = new(2026, 12, 15);

    private readonly Guid _owner = Guid.NewGuid();
    private readonly Guid _other = Guid.NewGuid();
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

    [DockerRequiredFact]
    public async Task A_second_run_on_the_same_day_replaces_the_row_instead_of_adding_one()
    {
        await UpsertAsync(Row(_owner, "MSFT", Day, "Wait", "price_unread", "{\"priceTag\":null}"));
        await UpsertAsync(Row(_owner, "MSFT", Day, "Buy", "buy", "{\"priceTag\":{\"class\":\"Fair\"}}"));

        var rows = await ListAsync(_owner);

        var row = rows.Should().ContainSingle().Subject;
        row.Word.Should().Be("Buy");
        row.RuleId.Should().Be("buy");
        row.Readings.Should().Contain("\"class\": \"Fair\"", "jsonb stores the readings normalised");
    }

    [DockerRequiredFact]
    public async Task Another_day_and_another_owner_are_separate_rows()
    {
        await UpsertAsync(Row(_owner, "MSFT", Day, "Buy", "buy", "{}"));
        await UpsertAsync(Row(_owner, "MSFT", Day.AddDays(1), "Wait", "rich", "{}"));
        await UpsertAsync(Row(_other, "MSFT", Day, "Avoid", "weak_business", "{}"));

        (await ListAsync(_owner)).Select(r => (r.AsOf, r.Word)).Should().Equal((Day, "Buy"), (Day.AddDays(1), "Wait"));
        (await ListAsync(_other)).Should().ContainSingle().Which.Word.Should().Be("Avoid");
    }

    private ResearchDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ResearchDbContext>().UseNpgsql(_database!.ConnectionString).Options,
            new FixedCurrentUser(null));

    private async Task UpsertAsync(VerdictDay row)
    {
        await using var db = CreateContext();
        await new VerdictDayRepository(db).UpsertUnscopedAsync(row);
    }

    private async Task<IReadOnlyList<VerdictDay>> ListAsync(Guid owner)
    {
        await using var db = CreateContext();
        return await new VerdictDayRepository(db).ListUnscopedAsync(owner, Day, Day.AddDays(30));
    }

    private static VerdictDay Row(Guid owner, string ticker, DateOnly day, string word, string rule, string readings) =>
        new()
        {
            UserId = owner,
            Ticker = ticker,
            AsOf = day,
            Word = word,
            RuleId = rule,
            RulesVersion = 3,
            BusinessScore = 78,
            PriceTag = "Fair",
            Origin = "held",
            Readings = readings,
            RecordedAt = new DateTimeOffset(day.Year, day.Month, day.Day, 2, 30, 0, TimeSpan.Zero),
        };
}
