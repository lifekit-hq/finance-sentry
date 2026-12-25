namespace FinanceSentry.Modules.Research.Application.Services;

using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Valuation;

/// <summary>
/// The enterprise-value -> equity bridge both valuation tools use (#1269), resolved once per target, and its reverse,
/// <see cref="EnterpriseValue"/>, which builds every enterprise value they compare. An enterprise value is built in one
/// currency, the statement currency: the reporting currency for the comps tool's own Yahoo figures, the statement
/// history's currency for the DCF. <see cref="NetDebt"/> and <see cref="Debt"/> are carried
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

    /// <summary>
    /// The enterprise value in the reporting currency: Yahoo's market capitalisation (the quoted price times every
    /// share class in units of the quoted listing) carried from the quote currency into the reporting currency, plus
    /// total debt, less total cash, from the same quoteSummary call. EBITDA, revenue, debt and cash are already in the
    /// reporting currency, so a multiple over this value is in one currency, and an ADR and its home listing give one
    /// company one value. It is the same debt less cash the bridge back to equity subtracts.
    /// <para>
    /// Yahoo's own <c>enterpriseValue</c> is never read: for a filer quoted in another currency than it reports in, it
    /// adds a market cap in one currency to debt and cash in another, or is further off (December 2026: 11.5 trillion
    /// for TSM against 56.7 trillion new Taiwan dollars, 28.6 trillion for ASML against 473 billion euros).
    /// </para>
    /// </summary>
    public static EnterpriseValueReading EnterpriseValue(ValuationCurrentMetrics metrics)
    {
        var inputs = metrics.Comps;
        if (metrics.MarketCap is not > 0m || inputs?.TotalDebt is not { } debt || inputs.TotalCash is not { } cash)
        {
            return new EnterpriseValueReading(null, CompsReasons.MissingData, null);
        }

        // Yahoo states the market cap in the major unit even when the price is quoted in the minor one (GBp).
        var (quoteCurrency, _) = MinorUnitCurrency.Normalize(metrics.Currency);
        var (rate, flag) = RateBetween(quoteCurrency, Trimmed(inputs.FinancialCurrency));
        return rate is { } toReporting
            ? new EnterpriseValueReading(metrics.MarketCap.Value * toReporting + debt - cash, null, flag)
            : new EnterpriseValueReading(null, CompsReasons.FxUnknown, flag);
    }

    private static decimal? Rate(string? from, string? to, List<string> flags)
    {
        var (rate, flag) = RateBetween(from, to);
        if (flag is not null)
        {
            flags.Add(flag);
        }

        return rate;
    }

    // Units of `to` per unit of `from`, and the flag that grades it (null when no conversion is needed). A currency
    // that is not stated is taken to be the other one.
    private static (decimal? Rate, string? Flag) RateBetween(string? from, string? to)
    {
        if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to) || string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
        {
            return (1m, null);
        }

        var fromUsd = CurrencyConverter.Convert(1m, from);
        var toUsd = CurrencyConverter.Convert(1m, to);
        return fromUsd.Status.Worst(toUsd.Status) switch
        {
            FxStatus.Unknown1To1 => (null, CompsFlags.FxUnknown),
            FxStatus.SeedTable => (fromUsd.Amount / toUsd.Amount, CompsFlags.FxSeedRate),
            _ => (fromUsd.Amount / toUsd.Amount, CompsFlags.FxConverted),
        };
    }

    private static string? Trimmed(string? currency) => string.IsNullOrWhiteSpace(currency) ? null : currency.Trim();
}

/// <summary>
/// An enterprise value from <see cref="ValuationBridge.EnterpriseValue"/>: <see cref="Value"/> in the reporting
/// currency, or null with <see cref="Reason"/> (<c>MISSING_DATA</c> without a market cap, debt or cash,
/// <c>FX_UNKNOWN</c> without a rate between the quote and reporting currencies). <see cref="FxFlag"/> grades the
/// market cap's conversion (<c>FX_CONVERTED</c>, <c>FX_SEED_RATE</c>, <c>FX_UNKNOWN</c>); null when none was needed.
/// </summary>
public readonly record struct EnterpriseValueReading(decimal? Value, string? Reason, string? FxFlag);
