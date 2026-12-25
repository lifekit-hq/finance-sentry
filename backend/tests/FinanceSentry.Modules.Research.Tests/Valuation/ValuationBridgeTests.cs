namespace FinanceSentry.Modules.Research.Tests.Valuation;

using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain.Valuation;
using FinanceSentry.Modules.Research.Infrastructure.Sources;
using FluentAssertions;
using Xunit;

/// <summary>
/// The equity bridge grades its conversions by the rates it used, and carries debt and cash into the currency the
/// statements are in. Two bugs: a host whose rate feed was down converted a euro filer on the hardcoded seed and
/// still flagged <c>FX_CONVERTED</c>, the flag a live rate gets; and on Petrobras as Yahoo served it on 2026-12-25
/// (dollar statements in the fundamentals timeseries, debt and cash in reais in quoteSummary) the DCF subtracted
/// the reais from a dollar enterprise value. Live rates are open.er-api.com's USD table published 2026-12-25
/// 00:02 UTC (units per USD: EUR 0.934272, GBP 0.782334, CAD 1.434995, BRL 5.648479), installed as the refresh job
/// installs them, as USD per unit.
/// </summary>
[Collection(RateTableCollection.Name)]
public sealed class ValuationBridgeTests : IDisposable
{
    private const decimal EurPerUsd = 0.934272m;
    private const decimal GbpPerUsd = 0.782334m;
    private const decimal CadPerUsd = 1.434995m;
    private const decimal ReaisPerDollar = 5.648479m;

    private const decimal TotalDebtReais = 362_505_011_200m;
    private const decimal TotalCashReais = 62_635_999_232m;

    public ValuationBridgeTests() => CurrencyConverter.ResetToSeed();

    public void Dispose() => CurrencyConverter.ResetToSeed();

    private static ValuationCurrentMetrics Listing(string quoteCurrency, decimal price, string reportingCurrency) => new(
        "TGT", price, TrailingPe: null, ForwardPe: null, EvToEbitda: null, DividendYield: null, ConsensusTarget: null,
        IsStale: false, NotApplicable: false, "Energy", "Oil & Gas E&P", Currency: quoteCurrency,
        Comps: new ValuationCompsInputs(
            EnterpriseValue: null, Ebitda: null, TotalRevenue: null, RevenueGrowth: null, EbitdaMargin: null,
            PriceToBook: null, TrailingEps: null, BookValuePerShare: null,
            TotalDebt: 400m, TotalCash: 100m, ImpliedSharesOutstanding: 100m, reportingCurrency));

    private static ValuationCurrentMetrics Petrobras()
    {
        var json = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory, "Unit", "Fixtures", "Yahoo", "quotesummary-valuation-PBR-2026-12-25.json"));
        return YahooValuationDataService.Parse(json, "PBR")!;
    }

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

    [Fact]
    public void Dollar_statements_take_the_debt_and_cash_at_the_dollar_rate()
    {
        CurrencyConverter.UpdateRates(new Dictionary<string, decimal> { ["BRL"] = 1m / ReaisPerDollar });
        var flags = new List<string>();

        var bridge = ValuationBridge.Resolve(Petrobras(), flags, statementCurrency: "USD");

        bridge.NetDebt.Should().BeApproximately((TotalDebtReais - TotalCashReais) / ReaisPerDollar, 1m);
        bridge.Debt.Should().BeApproximately(TotalDebtReais / ReaisPerDollar, 1m);
        bridge.ToQuotedUnit.Should().Be(1m, "dollar statements need no conversion to a dollar quote");
        flags.Should().Contain(CompsFlags.FxConverted);
    }

    [Fact]
    public void Without_a_rate_for_the_reais_dollar_statements_have_no_net_debt()
    {
        var flags = new List<string>();

        var bridge = ValuationBridge.Resolve(Petrobras(), flags, statementCurrency: "USD");

        bridge.NetDebt.Should().BeNull();
        bridge.Debt.Should().BeNull();
        flags.Should().Contain(CompsFlags.FxUnknown).And.NotContain(CompsFlags.NetDebtUnavailable);
    }
}
