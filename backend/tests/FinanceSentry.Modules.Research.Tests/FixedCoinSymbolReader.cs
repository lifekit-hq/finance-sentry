namespace FinanceSentry.Modules.Research.Tests;

using FinanceSentry.Core.Interfaces;

/// <summary>
/// <see cref="ICoinSymbolReader"/> over a fixed list: the coins the owner's crypto venues would have recorded, each on
/// Binance unless <see cref="On"/> names the venue, and through <see cref="OnThesis"/> coins only a thesis records. The
/// sources themselves are proven in <c>VenueCoinSymbolSourcePostgresTests</c> and
/// <c>ThesisCoinSymbolSourcePostgresTests</c>.
/// </summary>
internal sealed class FixedCoinSymbolReader : ICoinSymbolReader
{
    /// <summary>An owner with no crypto venue: every subject reads its own ticker.</summary>
    public static readonly FixedCoinSymbolReader None = new();

    private const string Binance = "binance";

    private readonly HashSet<string> coins;

    private readonly Dictionary<string, string> venues;

    public FixedCoinSymbolReader(params string[] coins)
        : this(coins.Select(c => (c, (string?)Binance)))
    {
    }

    private FixedCoinSymbolReader(IEnumerable<(string Coin, string? Provider)> records)
    {
        var list = records.ToList();
        coins = list.Select(r => r.Coin).ToHashSet(StringComparer.OrdinalIgnoreCase);
        venues = list.Where(r => r.Provider is not null)
            .ToDictionary(r => r.Coin, r => r.Provider!, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Coins the venue with provider slug <paramref name="provider"/> (<c>revolut_x</c>) recorded last.</summary>
    public static FixedCoinSymbolReader On(string provider, params string[] coins)
        => new(coins.Select(c => (c, (string?)provider)));

    /// <summary>Coins the owner recorded as a coin on a thesis and no venue of theirs ever recorded.</summary>
    public static FixedCoinSymbolReader OnThesis(params string[] coins)
        => new(coins.Select(c => (c, (string?)null)));

    public Task<IReadOnlySet<string>> ReadAsync(Guid userId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlySet<string>>(coins);

    public Task<IReadOnlyDictionary<string, string>> ReadVenuesAsync(Guid userId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyDictionary<string, string>>(venues);
}
