namespace FinanceSentry.Modules.Research.Application.Services;

using FinanceSentry.Core.Domain;
using FinanceSentry.Core.Interfaces;

/// <summary>
/// The symbol a research subject's price is read under, for every reader of one: the event recorder, thesis
/// performance, the track record, the weekly snapshot job, the monitor and recommendation scoring. A coin the owner's
/// crypto venues have recorded (<see cref="ICoinSymbolReader"/>; held now, sold, or only traded) reads its dollar pair
/// (<c>SOL-USD</c>); everything else reads its own ticker. Every reader of one subject must quote the same symbol: a
/// return pairs a price stamped on an event with a later one, and a coin's pair and the security sharing its symbol
/// trade at unrelated levels. A symbol held both as a coin and as a security reads as the coin.
/// </summary>
public sealed class SubjectQuoteSymbols(IEnumerable<string> coins)
{
    public static readonly SubjectQuoteSymbols None = new([]);

    private readonly HashSet<string> coins = coins.ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static async Task<SubjectQuoteSymbols> ReadAsync(ICoinSymbolReader reader, Guid userId, CancellationToken ct)
        => new(await reader.ReadAsync(userId, ct));

    public bool IsCoin(string ticker) => coins.Contains(ticker.Trim());

    /// <summary>The symbol to quote <paramref name="ticker"/> under, upper-case.</summary>
    public string For(string ticker)
        => DossierTickers.ToChartTicker(ticker, IsCoin(ticker) ? AssetClassNormalizer.Crypto : null);
}
