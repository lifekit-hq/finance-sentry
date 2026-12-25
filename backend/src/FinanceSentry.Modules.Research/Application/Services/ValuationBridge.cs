namespace FinanceSentry.Modules.Research.Application.Services;

using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Valuation;

/// <summary>
/// The enterprise-value -> equity bridge both valuation tools use (#1269), resolved once per target. An enterprise
/// value is built in one currency, the statement currency: the reporting currency for the comps tool's own Yahoo
/// figures, the statement history's currency for the DCF. <see cref="NetDebt"/> and <see cref="Debt"/> are carried
/// into it; <see cref="ToQuotedUnit"/> carries an amount from it to the unit the price is quoted in (currency
/// conversion and the minor-unit divisor, so GBp sits beside a pence price); <see cref="Shares"/> counts every share
/// class in units of the quoted listing. A null piece is missing - the flags say which - and is never replaced by a
/// zero.
/// </summary>
public sealed record ValuationBridge(decimal? NetDebt, decimal? Debt, decimal? Shares, decimal? ToQuotedUnit)
{
    public static readonly ValuationBridge Empty = new(null, null, null, null);

    /// <summary>
    /// Net debt = debt less cash; shares = Yahoo's implied count (market cap over price), else market cap over the
    /// price this tool quotes (flag <c>SHARES_FROM_MARKET_CAP</c>), else null: a reported count alone may cover one
    /// class only, so it is never a fallback. <paramref name="statementCurrency"/> is the currency the enterprise
    /// value is in; null means the reporting currency. Conversions go through <see cref="CurrencyConverter"/>:
    /// <c>FX_CONVERTED</c> when both legs are live rates, <c>FX_SEED_RATE</c> when either leg is still the
    /// hardcoded seed (the cross rate is only as good as its worse leg), <c>FX_UNKNOWN</c> with the converted piece
    /// null when a currency is not in its table.
    /// </summary>
    public static ValuationBridge Resolve(ValuationCurrentMetrics target, List<string> flags, string? statementCurrency = null)
    {
        var inputs = target.Comps;
        var reporting = Trimmed(inputs?.FinancialCurrency);
        var statements = Trimmed(statementCurrency) ?? reporting;
        var (quoteCurrency, divisor) = MinorUnitCurrency.Normalize(target.Currency);

        // Yahoo's debt and cash are in the reporting currency even when the statement history is not: PBR files
        // dollar statements while quoteSummary gives its debt and cash in reais.
        var toStatements = Rate(reporting, statements, flags);
        decimal? debt = inputs?.TotalDebt * toStatements;
        decimal? netDebt = inputs?.TotalDebt is { } total && inputs.TotalCash is { } cash ? (total - cash) * toStatements : null;
        if (inputs?.TotalDebt is null || inputs.TotalCash is null)
        {
            flags.Add(CompsFlags.NetDebtUnavailable);
        }

        decimal? shares = inputs?.ImpliedSharesOutstanding is > 0m ? inputs.ImpliedSharesOutstanding : null;
        if (shares is null && target.MarketCap is > 0m && target.Price is > 0m)
        {
            shares = target.MarketCap / (target.Price / divisor);
            flags.Add(CompsFlags.SharesFromMarketCap);
        }

        var toQuoted = Rate(statements, quoteCurrency, flags);
        return new ValuationBridge(netDebt, debt, shares, toQuoted is { } rate ? divisor * rate : null);
    }

    // Units of `to` per unit of `from`. A currency that is not stated is taken to be the other one.
    private static decimal? Rate(string? from, string? to, List<string> flags)
    {
        if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to) || string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
        {
            return 1m;
        }

        var fromUsd = CurrencyConverter.Convert(1m, from);
        var toUsd = CurrencyConverter.Convert(1m, to);
        switch (fromUsd.Status.Worst(toUsd.Status))
        {
            case FxStatus.Unknown1To1:
                flags.Add(CompsFlags.FxUnknown);
                return null;
            case FxStatus.SeedTable:
                flags.Add(CompsFlags.FxSeedRate);
                return fromUsd.Amount / toUsd.Amount;
            default:
                flags.Add(CompsFlags.FxConverted);
                return fromUsd.Amount / toUsd.Amount;
        }
    }

    private static string? Trimmed(string? currency) => string.IsNullOrWhiteSpace(currency) ? null : currency.Trim();
}
