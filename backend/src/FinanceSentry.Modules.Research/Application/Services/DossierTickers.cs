namespace FinanceSentry.Modules.Research.Application.Services;

/// <summary>
/// The dossier's benchmark. Whether a subject is a coin, and the symbol it is quoted under, is
/// <see cref="SubjectQuoteSymbols"/>'s.
/// </summary>
public static class DossierTickers
{
    /// <summary>The S&amp;P 500 baseline: the SPY ETF, which the chart source quotes like any equity.</summary>
    public const string Benchmark = "SPY";

    public const string BenchmarkLabel = "S&P 500 (SPY)";
}
