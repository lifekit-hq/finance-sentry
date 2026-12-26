namespace FinanceSentry.Modules.Research.Application.Services;

using FinanceSentry.Core.Domain;
using FinanceSentry.Core.Interfaces;

/// <summary>
/// Whether a subject is a coin, and the symbol its price is read under, for every reader of one: the event recorder,
/// thesis performance, the track record, the weekly snapshot job, the monitor, recommendation scoring and sizing, the
/// unit a proposal's size reads in, the asset dossier, its chart and its price bars, and the verdict coverage audit. A
/// coin the owner's crypto venues have recorded (held now, sold, or only traded) or the owner recorded as one on a
/// thesis (<see cref="ICoinSymbolReader"/>) reads its dollar pair (<c>SOL-USD</c>); everything else reads its own
/// ticker. A ticker the owner gave a price stand-in (<see cref="ICoinSymbolReader.ReadPriceProxiesAsync"/>, an
/// umbrella such as <c>CRYPTO</c> priced on <c>BITW</c>) reads the stand-in in its place, and the stand-in passes the
/// coin test as a ticker would; the stand-in wins over the ticker's own coin record, since it is the owner's explicit
/// choice of what prices the subject. Every reader of one subject must quote the same symbol: a return pairs a price
/// stamped on an event with a later one, and a coin's pair and the security sharing its symbol trade at unrelated
/// levels. A symbol held both as a coin and as a security reads as the coin. No other code decides a symbol is a coin
/// or maps it to its pair or its stand-in, so no reader can judge it from a held position alone and miss a coin the
/// owner has sold.
/// </summary>
public sealed class SubjectQuoteSymbols(
    IEnumerable<string> coins, IReadOnlyDictionary<string, string>? priceProxies = null)
{
    public static readonly SubjectQuoteSymbols None = new([]);

    private const string DollarPairSuffix = "-USD";

    private readonly HashSet<string> coins = coins.Select(c => c.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, string> priceProxies = (priceProxies ?? new Dictionary<string, string>())
        .ToDictionary(p => p.Key.Trim(), p => p.Value.Trim().ToUpperInvariant(), StringComparer.OrdinalIgnoreCase);

    public static async Task<SubjectQuoteSymbols> ReadAsync(ICoinSymbolReader reader, Guid userId, CancellationToken ct)
        => new(await reader.ReadAsync(userId, ct), await reader.ReadPriceProxiesAsync(userId, ct));

    /// <summary>The venues' coins, the recorded stand-ins and the book's held coins (<see cref="WithHeldCoins"/>).</summary>
    public static async Task<SubjectQuoteSymbols> ReadAsync(
        ICoinSymbolReader reader, Guid userId, BookFigures book, CancellationToken ct)
        => WithHeldCoins(await reader.ReadAsync(userId, ct), book, await reader.ReadPriceProxiesAsync(userId, ct));

    /// <summary>The recorded coins and the book's held coins, for a reader that has not read the book.</summary>
    public static async Task<SubjectQuoteSymbols> ReadAsync(
        ICoinSymbolReader reader, IBookFiguresService bookFigures, Guid userId, CancellationToken ct)
        => await ReadAsync(reader, userId, await bookFigures.ReadAsync(userId, ct), ct);

    /// <summary>
    /// For a reader that has the owner's book: a position held now under the crypto asset class is a coin as well,
    /// since a broker's crypto position is one no crypto venue records. A reader that degrades instead of failing
    /// passes null for a venue, stand-in or book read that threw.
    /// </summary>
    public static SubjectQuoteSymbols WithHeldCoins(
        IEnumerable<string>? coins, BookFigures? book, IReadOnlyDictionary<string, string>? priceProxies = null)
        => new(
            (coins ?? []).Concat(
                book?.Positions.Where(p => AssetClassNormalizer.Crypto.Equals(p.AssetClass, StringComparison.OrdinalIgnoreCase)).Select(p => p.Symbol) ?? []),
            priceProxies);

    public bool IsCoin(string ticker) => coins.Contains(ticker.Trim());

    /// <summary>The symbol to quote <paramref name="ticker"/> under, upper-case.</summary>
    public string For(string ticker)
    {
        var symbol = ticker.Trim().ToUpperInvariant();
        if (priceProxies.TryGetValue(symbol, out var proxy))
        {
            symbol = proxy;
        }

        return IsCoin(symbol) ? symbol + DollarPairSuffix : symbol;
    }
}
