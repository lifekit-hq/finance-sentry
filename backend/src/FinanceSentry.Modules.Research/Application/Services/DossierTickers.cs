namespace FinanceSentry.Modules.Research.Application.Services;

using FinanceSentry.Core.Domain;

/// <summary>
/// The dossier's benchmark and the crypto asset class test. The symbol a subject is quoted under is
/// <see cref="SubjectQuoteSymbols"/>'s.
/// </summary>
public static class DossierTickers
{
    /// <summary>The S&amp;P 500 baseline: the SPY ETF, which the chart source quotes like any equity.</summary>
    public const string Benchmark = "SPY";

    public const string BenchmarkLabel = "S&P 500 (SPY)";

    public static bool IsCrypto(string? assetClass)
        => string.Equals(assetClass, AssetClassNormalizer.Crypto, StringComparison.OrdinalIgnoreCase);
}
