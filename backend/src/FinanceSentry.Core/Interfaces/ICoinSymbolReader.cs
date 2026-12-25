namespace FinanceSentry.Core.Interfaces;

/// <summary>
/// The coins a user's crypto venues have recorded: every non-fiat asset held there, open or since closed, traded, or
/// moved in or out. A research subject (a thesis, candidate or recommendation) records only a ticker, and the price
/// source quotes a coin under its dollar pair (<c>SOL-USD</c>) while its bare symbol can be an unrelated listed security
/// (SOL a delisted stock, ETH and XRP exchange-traded funds). This is how a reader of a subject's price tells the two
/// apart once the owner has sold the coin. Runs with no person in scope, so implementations opt out of the Owner query
/// filter and keep their own user predicate.
/// </summary>
public interface ICoinSymbolReader
{
    /// <summary>Upper-case symbols, matched ignoring case.</summary>
    Task<IReadOnlySet<string>> ReadAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// The same coins as <see cref="ReadAsync"/>, upper-case and matched ignoring case, each with the provider slug
    /// (<c>binance</c>, <c>revolut_x</c>) of the venue that recorded it last: where a buy-back of a sold coin goes. An
    /// open holding counts as recorded at its last sync, a closed one when it closed, a fill or a movement at its own
    /// time.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> ReadVenuesAsync(Guid userId, CancellationToken ct = default);
}
