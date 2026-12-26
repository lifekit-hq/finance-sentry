namespace FinanceSentry.Modules.Research.Domain.Scoring;

using System.Globalization;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain.Valuation;

/// <summary>
/// The price tag (verdict rules v3): today's price against a fair-value range built from the DCF and the peer comparison.
/// Low is the lower of the two models' lows and high the higher of their highs. Cheap at or below
/// <see cref="VerdictOptions.CheapAtOrBelowFairLowShare"/> of low, Rich at or above
/// <see cref="VerdictOptions.RichAtOrAboveFairHighShare"/> of high, Fair between. Unread when neither model could be read,
/// or when the high end is more than <see cref="VerdictOptions.ModelsDisagreeAboveRatio"/> times the low end (the models
/// disagree widely). Only when neither model could be read does the own-history P/E premium stand in, and it is unread
/// when it is missing too: a pair of models that contradict each other is no reason to trust a third reading over them.
/// A stale price decides nothing: the tag is unread. Pure and deterministic.
/// </summary>
public static class PriceTagScorer
{
    private const decimal PercentScale = 100m;

    public static PriceTagReading Read(PriceTagInputs inputs, VerdictOptions options)
    {
        if (inputs.PriceStale)
        {
            return Unread(inputs, PriceTagBases.None, "the price is stale, so it decides nothing");
        }

        if (inputs.Price is not > 0m)
        {
            return Unread(inputs, PriceTagBases.None, "no price could be read");
        }

        var price = inputs.Price.Value;
        var dcf = Usable(inputs.DcfLow, inputs.DcfHigh, inputs.DcfCurrency, inputs.Currency);
        var peers = inputs.PeerValue is > 0m && CurrencyMatches(inputs.PeerCurrency, inputs.Currency) ? inputs.PeerValue : null;

        decimal? low = null;
        decimal? high = null;
        string basis;
        if (dcf is { } d && peers is { } p)
        {
            low = Math.Min(d.Low, p);
            high = Math.Max(d.High, p);
            basis = PriceTagBases.DcfAndPeers;
        }
        else if (dcf is { } only)
        {
            (low, high) = (only.Low, only.High);
            basis = PriceTagBases.DcfOnly;
        }
        else if (peers is { } peerOnly)
        {
            (low, high) = (peerOnly, peerOnly);
            basis = PriceTagBases.PeersOnly;
        }
        else
        {
            basis = PriceTagBases.None;
        }

        if (low is { } l && high is { } h)
        {
            if (h > l * options.ModelsDisagreeAboveRatio)
            {
                return Unread(
                    inputs, PriceTagBases.None,
                    $"the DCF and the peer comparison disagree widely ({Money(l)} to {Money(h)}), so the price tag is unread");
            }

            var buyBelow = h * options.RichAtOrAboveFairHighShare;
            var cls = price <= l * options.CheapAtOrBelowFairLowShare ? PriceTagClass.Cheap
                : price >= buyBelow ? PriceTagClass.Rich
                : PriceTagClass.Fair;
            var source = basis switch
            {
                PriceTagBases.DcfAndPeers => "the DCF and the peer comparison",
                PriceTagBases.DcfOnly => $"the DCF alone (the peer comparison could not be read{PeerWhy(inputs)})",
                _ => $"the peer comparison alone (the DCF could not be read{DcfWhy(inputs)})",
            };
            return new PriceTagReading(
                cls, basis, price, l, h, dcf?.Low, dcf?.High, peers, inputs.OwnHistoryPremiumPct,
                cls == PriceTagClass.Rich ? decimal.Round(buyBelow, 2) : null, inputs.Currency,
                $"price {Money(price)} against fair value {Money(l)} to {Money(h)} from {source}",
                inputs.DcfReason, inputs.DcfDetail, inputs.PeerReason);
        }

        return OwnHistory(
            inputs, options,
            $"neither the DCF nor the peer comparison could be read{DcfWhy(inputs, "the DCF: ")}{PeerWhy(inputs, "the peer comparison: ")}");
    }

    private static PriceTagReading OwnHistory(
        PriceTagInputs inputs, VerdictOptions options, string whyFallback)
    {
        if (inputs.OwnHistoryPremiumPct is not { } premium)
        {
            return Unread(inputs, PriceTagBases.None, $"{whyFallback}, and the P/E has no five-year average to read against");
        }

        var cls = premium > options.OwnHistoryBandPct ? PriceTagClass.Rich
            : premium < -options.OwnHistoryBandPct ? PriceTagClass.Cheap
            : PriceTagClass.Fair;

        // The price at which the premium would sit at the Rich line: price over (1 + premium) times (1 + band).
        var buyBelow = cls == PriceTagClass.Rich && inputs.Price is { } price
            ? decimal.Round(price * (1m + (options.OwnHistoryBandPct / PercentScale)) / (1m + (premium / PercentScale)), 2)
            : (decimal?)null;
        return new PriceTagReading(
            cls, PriceTagBases.OwnHistory, inputs.Price, null, null, null, null, null, premium, buyBelow, inputs.Currency,
            $"{whyFallback}; the P/E sits {Signed(premium)}% against its own five-year average",
            inputs.DcfReason, inputs.DcfDetail, inputs.PeerReason);
    }

    private static PriceTagReading Unread(PriceTagInputs inputs, string basis, string reason) =>
        new(PriceTagClass.Unread, basis, inputs.Price, null, null, inputs.DcfLow, inputs.DcfHigh, inputs.PeerValue,
            inputs.OwnHistoryPremiumPct, null, inputs.Currency, reason, inputs.DcfReason, inputs.DcfDetail, inputs.PeerReason);

    // Both helpers add nothing when the model gave no reason, so a read without one keeps its earlier words.
    private static string DcfWhy(PriceTagInputs inputs, string lead = "") =>
        inputs.DcfReason is null ? string.Empty
            : $": {lead}{PlainReason(inputs.DcfReason)}{(inputs.DcfDetail is { Length: > 0 } detail ? $" ({detail})" : string.Empty)}";

    private static string PeerWhy(PriceTagInputs inputs, string lead = "") =>
        inputs.PeerReason is null ? string.Empty : $": {lead}{PlainReason(inputs.PeerReason)}";

    private static string PlainReason(string code) => code switch
    {
        DcfReasons.NoOperatingProfit => "no operating profit",
        DcfReasons.CashFlowUnavailable => "no cash-flow figures",
        DcfReasons.EquityBridgeUnavailable => "no debt, cash or share count",
        _ => code.ToLowerInvariant().Replace('_', ' '),
    };

    private static (decimal Low, decimal High)? Usable(decimal? low, decimal? high, string? currency, string? priceCurrency)
    {
        if (low is not > 0m || !CurrencyMatches(currency, priceCurrency))
        {
            return null;
        }

        return (low.Value, high is > 0m && high >= low ? high.Value : low.Value);
    }

    private static bool CurrencyMatches(string? modelCurrency, string? priceCurrency) =>
        modelCurrency is null || priceCurrency is null || string.Equals(modelCurrency, priceCurrency, StringComparison.OrdinalIgnoreCase);

    private static string Money(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Signed(decimal value) =>
        (value > 0m ? "+" : string.Empty) + value.ToString("0.#", CultureInfo.InvariantCulture);
}
