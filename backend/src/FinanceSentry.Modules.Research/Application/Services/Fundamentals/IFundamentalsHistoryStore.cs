namespace FinanceSentry.Modules.Research.Application.Services.Fundamentals;

using FinanceSentry.Modules.Research.Domain;

/// <summary>
/// The facts a rolling-window source (<see cref="IFundamentalsSource.ServesRollingWindow"/>) has served, kept per
/// provider and ticker so a period stays readable after the provider stops serving it. A period is one concept,
/// fiscal period and period end.
/// </summary>
public interface IFundamentalsHistoryStore
{
    /// <summary>
    /// Keeps <paramref name="served"/>, the facts <paramref name="provider"/> answered for <paramref name="ticker"/>
    /// (a period it now reports differently overwrites the kept one), and returns the kept facts of that provider and
    /// ticker for every period <paramref name="served"/> does not carry. Each returned fact's provenance is the read
    /// that served its value.
    /// </summary>
    Task<IReadOnlyList<FundamentalFact>> KeepAsync(
        string provider, string ticker, IReadOnlyList<FundamentalFact> served, CancellationToken ct);
}
