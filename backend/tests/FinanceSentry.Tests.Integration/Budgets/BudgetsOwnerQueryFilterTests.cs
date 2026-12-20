namespace FinanceSentry.Tests.Integration.Budgets;

using FinanceSentry.Core.Auth;
using FinanceSentry.Modules.Budgets.Domain;
using FinanceSentry.Modules.Budgets.Infrastructure.Persistence;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

/// <summary>
/// The Owner query filter on <see cref="BudgetsDbContext"/>: a context acting for one person sees only that
/// person's budgets and a context with no person in scope sees none.
/// Real Postgres, matching the other filter suites.
/// </summary>
[Trait("Category", "Integration")]
public sealed class BudgetsOwnerQueryFilterTests : IAsyncLifetime
{
    private readonly Guid _userA = Guid.NewGuid();
    private readonly Guid _userB = Guid.NewGuid();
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

    // Null acts as a background job: no person in scope.
    private BudgetsDbContext CreateContext(Guid? actingUser = null) =>
        new(new DbContextOptionsBuilder<BudgetsDbContext>().UseNpgsql(_database!.ConnectionString).Options,
            new FixedCurrentUser(actingUser));

    private async Task SeedAsync()
    {
        // Inserts are not filtered, so a no-person context writes any user's rows.
        await using var seed = CreateContext();
        var a = Budget.Create(_userA, "FOOD_AND_DRINK", 100m, "USD");
        var b = Budget.Create(_userB, "FOOD_AND_DRINK", 100m, "USD");
        seed.Budgets.AddRange(a, b);
        await seed.SaveChangesAsync();
    }

    [DockerRequiredFact]
    public void Every_per_user_entity_declares_the_Owner_filter()
    {
        using var ctx = CreateContext();

        var perUser = ctx.Model.GetEntityTypes().Where(e => e.FindProperty("UserId") is not null).ToList();

        perUser.Should().HaveCount(1);
        perUser.Should().OnlyContain(
            e => e.GetDeclaredQueryFilters().Any(f => f.Key == OwnerQueryFilter.Name),
            "a per-user entity without the Owner filter would be readable across people");
    }

    [DockerRequiredFact]
    public async Task Each_person_sees_only_their_own_rows_and_no_person_sees_none()
    {
        await SeedAsync();

        await using (var asA = CreateContext(_userA))
            (await asA.Budgets.Select(x => x.UserId).ToListAsync()).Should().Equal(_userA);

        await using (var asB = CreateContext(_userB))
        {
            (await asB.Budgets.AnyAsync(x => x.UserId == _userA)).Should().BeFalse(
                "the filter holds even when a query names another person explicitly");
        }

        await using var asNoOne = CreateContext();
        (await asNoOne.Budgets.AnyAsync()).Should().BeFalse("no person in scope matches no row");
    }
}
