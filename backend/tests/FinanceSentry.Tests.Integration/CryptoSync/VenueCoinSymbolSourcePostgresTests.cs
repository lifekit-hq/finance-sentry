namespace FinanceSentry.Tests.Integration.CryptoSync;

using FinanceSentry.Modules.CryptoSync.Application.Services;
using FinanceSentry.Modules.CryptoSync.Domain;
using FinanceSentry.Modules.CryptoSync.Domain.Interfaces;
using FinanceSentry.Modules.CryptoSync.Infrastructure.Persistence;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

/// <summary>
/// Goal: a coin thesis reads its price under its dollar pair whether or not the owner still holds the coin. The coins
/// a person's venues recorded are every non-fiat asset held there, open or closed, bought or sold, or moved in or out,
/// read with no person in scope (the weekly job and the monitor run as no one), and never another person's.
/// </summary>
[Trait("Category", "Integration")]
public sealed class VenueCoinSymbolSourcePostgresTests : IAsyncLifetime
{
    private static readonly DateTime At = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);

    private readonly Guid _owner = Guid.NewGuid();
    private readonly Guid _someoneElse = Guid.NewGuid();
    private TestDatabase? _database;

    public async Task InitializeAsync()
    {
        _database = await PostgresServer.Postgres14.CreateDatabaseAsync();
        await using var setup = CreateContext();
        await setup.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    private CryptoSyncDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<CryptoSyncDbContext>().UseNpgsql(_database!.ConnectionString).Options,
            new FixedCurrentUser(null));

    [DockerRequiredFact]
    public async Task Reads_held_closed_traded_and_moved_coins_and_leaves_out_fiat_and_other_peoples_coins()
    {
        var sold = CryptoHolding.Create(_owner, CryptoExchangeProvider.Binance, "XRP", 0m, 0m, 0m);
        sold.Close();
        await SeedAsync(
            CryptoHolding.Create(_owner, CryptoExchangeProvider.Binance, "SOL", 10m, 0m, 609.90m),
            sold,
            CryptoHolding.Create(_owner, CryptoExchangeProvider.RevolutX, "USD", 50m, 0m, 50m, isFiat: true),
            CryptoTradeRecord.Create(_owner, CryptoExchangeProvider.Binance,
                new CryptoTrade("t-1", "ETH", "USDT", 0.5m, 1379.59m, 689.80m, true, At)),
            CryptoFlowEvent.Create(_owner, CryptoExchangeProvider.RevolutX,
                new CryptoFlow("f-1", CryptoFlowTypes.Receive, At, 20m, "TON", false, 1.6m, null, null, "wallet", "completed"), At),
            CryptoFlowEvent.Create(_owner, CryptoExchangeProvider.RevolutX,
                new CryptoFlow("f-2", CryptoFlowTypes.Receive, At, 500m, "EUR", true, null, null, null, "revolut", "completed"), At),
            CryptoHolding.Create(_someoneElse, CryptoExchangeProvider.Binance, "DOGE", 100m, 0m, 13m));

        await using var db = CreateContext();
        var coins = await new VenueCoinSymbolSource(db).ReadAsync(_owner);

        coins.Should().BeEquivalentTo(new[] { "SOL", "XRP", "ETH", "TON" });
        coins.Contains("eth").Should().BeTrue("the readers look a thesis ticker up ignoring case");
    }

    /// <summary>
    /// Goal: a buy-back of a sold coin names the crypto venue that recorded it. A coin can pass through two venues, so
    /// the one whose record is latest names it: ADA received on Revolut X and later sold on Binance goes back to
    /// Binance; DOT sold on Binance and later received on Revolut X goes to Revolut X. Prices are Yahoo's daily closes
    /// for each pair on the record's day.
    /// </summary>
    [DockerRequiredFact]
    public async Task Names_each_coin_by_the_venue_that_recorded_it_last()
    {
        var october = new DateTime(2026, 10, 24, 7, 30, 0, DateTimeKind.Utc);
        await SeedAsync(
            CryptoFlowEvent.Create(_owner, CryptoExchangeProvider.RevolutX,
                new CryptoFlow("f-ada", CryptoFlowTypes.Receive, october, 1_000m, "ADA", false, 0.2079m, null, null, "wallet", "completed"), october),
            CryptoTradeRecord.Create(_owner, CryptoExchangeProvider.Binance,
                new CryptoTrade("t-ada", "ADA", "USDT", 1_000m, 0.1196m, 119.60m, false, At)),
            CryptoTradeRecord.Create(_owner, CryptoExchangeProvider.Binance,
                new CryptoTrade("t-dot", "DOT", "USDT", 40m, 1.049m, 41.96m, false, october)),
            CryptoFlowEvent.Create(_owner, CryptoExchangeProvider.RevolutX,
                new CryptoFlow("f-dot", CryptoFlowTypes.Receive, At, 40m, "DOT", false, 0.5334m, null, null, "wallet", "completed"), At));

        await using var db = CreateContext();
        var venues = await new VenueCoinSymbolSource(db).ReadVenuesAsync(_owner);

        venues.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["ADA"] = CryptoExchangeProvider.Binance,
            ["DOT"] = CryptoExchangeProvider.RevolutX,
        });
    }

    private async Task SeedAsync(params object[] entities)
    {
        await using var seed = CreateContext();
        seed.AddRange(entities);
        await seed.SaveChangesAsync();
    }
}
