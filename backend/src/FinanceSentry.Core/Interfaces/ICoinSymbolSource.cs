namespace FinanceSentry.Core.Interfaces;

/// <summary>
/// One record of which symbols a user's coins are: the crypto venues' holdings, fills and transfers, or the theses
/// on which the owner recorded that the ticker names a coin. <see cref="ICoinSymbolReader"/> is the union of every
/// registered source. Runs with no person in scope, so implementations opt out of the Owner query filter and keep
/// their own user predicate.
/// </summary>
public interface ICoinSymbolSource
{
    /// <summary>Upper-case symbols, matched ignoring case.</summary>
    Task<IReadOnlySet<string>> ReadAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// The coins this source places on a crypto venue, as <see cref="ICoinSymbolReader.ReadVenuesAsync"/> reads them.
    /// A source that records no venue, such as a thesis, returns none.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> ReadVenuesAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// The price stand-ins this source records, as <see cref="ICoinSymbolReader.ReadPriceProxiesAsync"/> reads them.
    /// Only a thesis records one; a crypto venue returns none.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> ReadPriceProxiesAsync(Guid userId, CancellationToken ct = default);
}
