namespace FinanceSentry.Core.Services;

using FinanceSentry.Core.Interfaces;

/// <summary>
/// <see cref="ICoinSymbolReader"/> as the union of every <see cref="ICoinSymbolSource"/>: a symbol any source names is
/// a coin, and a coin any source places on a venue keeps that venue. Sources are read one after another: a scoped
/// database context serves one query at a time.
/// </summary>
public sealed class CoinSymbolReader(IEnumerable<ICoinSymbolSource> sources) : ICoinSymbolReader
{
    public async Task<IReadOnlySet<string>> ReadAsync(Guid userId, CancellationToken ct = default)
    {
        var coins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in sources)
        {
            coins.UnionWith(await source.ReadAsync(userId, ct));
        }

        return coins;
    }

    public async Task<IReadOnlyDictionary<string, string>> ReadVenuesAsync(Guid userId, CancellationToken ct = default)
    {
        var venues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in sources)
        {
            // Only the crypto venues' source names a venue, so no two sources compete for a coin; were a second one
            // added, the first registered would keep a coin both name.
            foreach (var (coin, provider) in await source.ReadVenuesAsync(userId, ct))
            {
                venues.TryAdd(coin, provider);
            }
        }

        return venues;
    }

    public async Task<IReadOnlyDictionary<string, string>> ReadPriceProxiesAsync(Guid userId, CancellationToken ct = default)
    {
        var proxies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in sources)
        {
            // Only the theses' source records a stand-in; were a second one added, the first registered would keep a
            // ticker both name.
            foreach (var (ticker, proxy) in await source.ReadPriceProxiesAsync(userId, ct))
            {
                proxies.TryAdd(ticker, proxy);
            }
        }

        return proxies;
    }
}
