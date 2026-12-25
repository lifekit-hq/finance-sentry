namespace FinanceSentry.Modules.Research.Tests.Valuation;

using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain.Valuation;
using FluentAssertions;
using Xunit;

/// <summary>
/// The equity bridge grades its reporting -> quote conversion by the rates it used. The bug: a host whose rate
/// feed was down converted a euro filer on the hardcoded seed and still flagged <c>FX_CONVERTED</c>, the flag a
/// live rate gets. Live rates are open.er-api.com's USD table published 2026-12-25 00:02 UTC (units per USD:
/// EUR 0.934272, GBP 0.782334, CAD 1.434995), installed as the refresh job installs them, as USD per unit.
/// </summary>
[Collection(RateTableCollection.Name)]
public sealed class ValuationBridgeTests : IDisposable
{
    private const decimal EurPerUsd = 0.934272m;
    private const decimal GbpPerUsd = 0.782334m;
    private const decimal CadPerUsd = 1.434995m;

    public ValuationBridgeTests() => CurrencyConverter.ResetToSeed();

    public void Dispose() => CurrencyConverter.ResetToSeed();

    private static ValuationCurrentMetrics Listing(string quoteCurrency, decimal price, string reportingCurrency) => new(
        "TGT", price, TrailingPe: null, ForwardPe: null, EvToEbitda: null, DividendYield: null, ConsensusTarget: null,
        IsStale: false, NotApplicable: false, "Energy", "Oil & Gas E&P", Currency: quoteCurrency,
        Comps: new ValuationCompsInputs(
            EnterpriseValue: null, Ebitda: null, TotalRevenue: null, RevenueGrowth: null, EbitdaMargin: null,
            PriceToBook: null, TrailingEps: null, BookValuePerShare: null,
            TotalDebt: 400m, TotalCash: 100m, SharesOutstanding: 100m, reportingCurrency));

    [Fact]
    public void A_cad_filer_quoted_in_dollars_on_live_rates_reads_FX_CONVERTED()
    {
        CurrencyConverter.UpdateRates(new Dictionary<string, decimal>
        {
            ["EUR"] = 1m / EurPerUsd, ["GBP"] = 1m / GbpPerUsd, ["CAD"] = 1m / CadPerUsd,
        });
        var flags = new List<string>();

        var bridge = ValuationBridge.Resolve(Listing("USD", 40m, "CAD"), flags);

        flags.Should().Contain(CompsFlags.FxConverted).And.NotContain(CompsFlags.FxSeedRate);
        bridge.ToQuotedUnit.Should().Be(1m / CadPerUsd, "one Canadian dollar is 1 / 1.434995 US dollars on that table");
    }

    [Fact]
    public void A_live_reporting_rate_against_a_quote_currency_left_on_the_seed_reads_FX_SEED_RATE()
    {
        // A refresh that lacked sterling: the seed's GBP rate fills the gap, so the euro -> pence cross rests on it.
        CurrencyConverter.UpdateRates(new Dictionary<string, decimal> { ["EUR"] = 1m / EurPerUsd, ["CAD"] = 1m / CadPerUsd });
        var flags = new List<string>();

        var bridge = ValuationBridge.Resolve(Listing("GBp", 2000m, "EUR"), flags);

        flags.Should().Contain(CompsFlags.FxSeedRate).And.NotContain(CompsFlags.FxConverted);
        bridge.ToQuotedUnit.Should().BeApproximately(
            100m * (1m / EurPerUsd) / CurrencyConverter.FallbackRates["GBP"], 0.000000001m,
            "a euro is 1 / 0.934272 dollars live, a pound the seed's 1.27 dollars, and a pound 100 pence");
    }
}
