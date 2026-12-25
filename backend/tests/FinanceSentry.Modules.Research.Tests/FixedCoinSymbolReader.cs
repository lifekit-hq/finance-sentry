namespace FinanceSentry.Modules.Research.Tests;

using FinanceSentry.Core.Interfaces;

/// <summary>
/// <see cref="ICoinSymbolReader"/> over a fixed list: the coins the owner's crypto venues would have recorded, each on
/// Binance unless <see cref="On"/> names the venue. The CryptoSync reader itself, over holdings, fills and transfers, is
/// proven in <c>CoinSymbolReaderPostgresTests</c>.
/// </summary>
internal sealed class FixedCoinSymbolReader : ICoinSymbolReader
{
    /// <summary>An owner with no crypto venue: every subject reads its own ticker.</summary>
    public static readonly FixedCoinSymbolReader None = new();

    private const string Binance = "binance";

    private readonly Dictionary<string, string> venues;

    public FixedCoinSymbolReader(params string[] coins)
        : this(coins.Select(c => (c, Binance)))
    {
    }

    private FixedCoinSymbolReader(IEnumerable<(string Coin, string Provider)> venues)
        => this.venues = venues.ToDictionary(v => v.Coin, v => v.Provider, StringComparer.OrdinalIgnoreCase);

    /// <summary>Coins the venue with provider slug <paramref name="provider"/> (<c>revolut_x</c>) recorded last.</summary>
    public static FixedCoinSymbolReader On(string provider, params string[] coins)
        => new(coins.Select(c => (c, provider)));

    public Task<IReadOnlySet<string>> ReadAsync(Guid userId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlySet<string>>(venues.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase));

    public Task<IReadOnlyDictionary<string, string>> ReadVenuesAsync(Guid userId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyDictionary<string, string>>(venues);
}
