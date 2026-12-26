namespace FinanceSentry.Tests.Unit.Core;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Core.Services;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

/// <summary>
/// Goal: a thesis on a coin no crypto venue of the owner ever recorded reads its price under the coin's dollar pair.
/// The price readers ask one <see cref="ICoinSymbolReader"/>, which names a symbol as a coin when any record does:
/// the venues' (SOL held, XRP sold) or the theses' (LINK recorded as a coin). Each source is registered the way its
/// module registers it.
/// </summary>
public sealed class CoinSymbolReaderTests
{
    private sealed class Venues : ICoinSymbolSource
    {
        public static readonly IReadOnlyDictionary<string, string> Recorded =
            new Dictionary<string, string> { ["SOL"] = "binance", ["XRP"] = "revolut_x" };

        public Task<IReadOnlySet<string>> ReadAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlySet<string>>(Recorded.Keys.ToHashSet());

        public Task<IReadOnlyDictionary<string, string>> ReadVenuesAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult(Recorded);

        public Task<IReadOnlyDictionary<string, string>> ReadPriceProxiesAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());
    }

    private sealed class Theses : ICoinSymbolSource
    {
        public Task<IReadOnlySet<string>> ReadAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlySet<string>>(new HashSet<string> { "LINK" });

        public Task<IReadOnlyDictionary<string, string>> ReadVenuesAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());

        public Task<IReadOnlyDictionary<string, string>> ReadPriceProxiesAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string> { ["CRYPTO"] = "BITW" });
    }

    [Fact]
    public async Task A_symbol_any_record_names_is_a_coin()
    {
        await using var provider = Registered();
        using var scope = provider.CreateScope();

        var coins = await scope.ServiceProvider.GetRequiredService<ICoinSymbolReader>().ReadAsync(Guid.NewGuid());

        coins.Should().BeEquivalentTo(new[] { "SOL", "XRP", "LINK" });
        coins.Contains("link").Should().BeTrue("the readers look a thesis ticker up ignoring case");
    }

    /// <summary>
    /// Goal (FIS-79): a buy-back of a sold coin names the crypto venue that recorded it last. The theses' record sits
    /// beside the venues' and must leave each venue coin's venue as the venues recorded it.
    /// </summary>
    [Fact]
    public async Task A_venue_coin_keeps_the_venue_that_recorded_it_beside_the_theses_record()
    {
        await using var provider = Registered();
        using var scope = provider.CreateScope();

        var venues = await scope.ServiceProvider.GetRequiredService<ICoinSymbolReader>().ReadVenuesAsync(Guid.NewGuid());

        venues.Should().BeEquivalentTo(new Dictionary<string, string> { ["SOL"] = "binance", ["XRP"] = "revolut_x" });
        venues["xrp"].Should().Be("revolut_x", "the order line looks a ticker up ignoring case");
    }

    // Goal: the CRYPTO umbrella thesis is priced on the measure the owner chose for it (BITW). The theses' record of
    // that stand-in reaches the readers beside the venues, which record none.
    [Fact]
    public async Task A_thesis_stand_in_reaches_the_readers_beside_the_venues()
    {
        await using var provider = Registered();
        using var scope = provider.CreateScope();

        var standIns = await scope.ServiceProvider.GetRequiredService<ICoinSymbolReader>().ReadPriceProxiesAsync(Guid.NewGuid());

        standIns.Should().BeEquivalentTo(new Dictionary<string, string> { ["CRYPTO"] = "BITW" });
        standIns["crypto"].Should().Be("BITW", "the readers look a thesis ticker up ignoring case");
    }

    private static ServiceProvider Registered()
    {
        var services = new ServiceCollection();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICoinSymbolSource, Venues>());
        services.AddCoinSymbols();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICoinSymbolSource, Theses>());
        services.AddCoinSymbols();
        return services.BuildServiceProvider();
    }
}
