namespace FinanceSentry.Modules.Research.Application.Services.Etf;

/// <summary>What a fund holding listed under a symbol that is not an equity turned out to be.</summary>
public enum HoldingListingKind
{
    /// <summary>Neither cash nor an equity listing of the same company could be found (or the read failed).</summary>
    Unresolved,

    /// <summary>The same company's equity trades under <see cref="HoldingListing.EquitySymbol"/>.</summary>
    Equity,

    /// <summary>A money-market fund: the fund's cash, which the look-through leaves out of its shares.</summary>
    Cash,
}

/// <summary>The answer for one holding; <see cref="EquitySymbol"/> is set only for <see cref="HoldingListingKind.Equity"/>.</summary>
public sealed record HoldingListing(HoldingListingKind Kind, string? EquitySymbol = null)
{
    public static HoldingListing Unresolved { get; } = new(HoldingListingKind.Unresolved);

    public static HoldingListing Cash { get; } = new(HoldingListingKind.Cash);

    public static HoldingListing Equity(string symbol) => new(HoldingListingKind.Equity, symbol);
}

/// <summary>
/// Re-resolves a fund holding whose listed symbol is not an equity. Holdings lists can name a company under a
/// stub listing that is typed as a fund: Yahoo lists the Roundhill Memory ETF's Samsung Electronics line as 005930.KQ, a
/// KOSDAQ mutual-fund stub, while the shares trade as 005930.KS. The look-through asks only about a holding whose own
/// valuation read said "not an equity", so an equity holding costs no extra read.
/// </summary>
public interface IHoldingListingResolver
{
    /// <summary>
    /// Cash for a money-market fund; the equity listing of the same company (same code on another exchange, and a name
    /// that agrees with <paramref name="name"/> when one is given) when there is one; otherwise unresolved.
    /// </summary>
    Task<HoldingListing> ResolveAsync(string symbol, string? name, CancellationToken ct);
}
