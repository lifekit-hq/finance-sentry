namespace FinanceSentry.Core.Interfaces;

/// <summary>
/// The symbols that name a user's coins: the union of every <see cref="ICoinSymbolSource"/>, which are every non-fiat
/// asset the user's crypto venues hold or held, traded, or moved in or out, and every ticker the owner recorded as a
/// coin on a thesis. A research subject (a thesis, candidate or recommendation) records only a ticker, and the price
/// source quotes a coin under its dollar pair (<c>SOL-USD</c>) while its bare symbol can be an unrelated listed security
/// (SOL a delisted stock, ETH and XRP exchange-traded funds, LINK an equity). This is how a reader of a subject's price
/// tells the two apart, whether the owner has sold the coin or never held it on a venue.
/// </summary>
public interface ICoinSymbolReader
{
    /// <summary>Upper-case symbols, matched ignoring case.</summary>
    Task<IReadOnlySet<string>> ReadAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// The coins of <see cref="ReadAsync"/> a crypto venue recorded, upper-case and matched ignoring case, each with the
    /// provider slug (<c>binance</c>, <c>revolut_x</c>) of the venue that recorded it last: where a buy-back of a sold
    /// coin goes. An open holding counts as recorded at its last sync, a closed one when it closed, a fill or a movement
    /// at its own time. A coin only a thesis records names no venue and is left out, so its keys are no test of a coin.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> ReadVenuesAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// The price stand-ins of every <see cref="ICoinSymbolSource"/>: each ticker that names no instrument (an umbrella
    /// over an asset class, such as <c>CRYPTO</c>) mapped to the listed symbol the owner chose to price in its place
    /// (<c>BITW</c>), both upper-case, keys matched ignoring case. A reader of a subject's price quotes the stand-in
    /// wherever it would quote the ticker, through the same coin test.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> ReadPriceProxiesAsync(Guid userId, CancellationToken ct = default);
}
