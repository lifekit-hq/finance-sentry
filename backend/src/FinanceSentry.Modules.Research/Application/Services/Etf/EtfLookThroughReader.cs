namespace FinanceSentry.Modules.Research.Application.Services.Etf;

using System.Text.RegularExpressions;
using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Domain.Scoring;
using Microsoft.Extensions.Logging;

/// <summary>Scores one holding with the single-name rules, given the valuation axis already read for it.</summary>
public delegate Task<ScorecardResult> ScoreSingleName(
    string symbol,
    ScorecardValuationAxis valuation,
    string? sector,
    string? industry,
    IReadOnlyList<decimal?>? peerForwardPes,
    CancellationToken ct);

/// <summary>
/// An ETF's look-through: the published basis, the BUY-or-better and AVOID shares the ETF table reads, and what those
/// shares stand on (how many holdings were listed, how much of them is cash) for the verdict's reasons.
/// </summary>
public sealed record EtfLookThroughRead(
    ScorecardLookThrough Basis,
    decimal? BuyWeightSharePct,
    decimal? AvoidWeightSharePct = null,
    LookThroughReading? Reading = null);

/// <summary>
/// Looks an ETF through to its top 10 holdings (issue #1324): reads the holdings (<see cref="IFundHoldingsSource"/>),
/// scores each with the same single-name rules a stock gets, and totals the weight reading BUY or better. Holdings are
/// scored one after another because the structure and fundamentals reads share the request's one scoped DbContext. A
/// holding is scored without a look-through of its own, so a fund of funds can never recurse. A holding whose own
/// valuation read says it is not an equity is first re-resolved (<see cref="IHoldingListingResolver"/>): a money-market
/// line is the fund's cash and stays out of both shares, and a fund stub of a listed company is scored under that
/// company's equity listing. A line listed without a symbol is cash when its name says so (see <see cref="NamesCash"/>).
/// A holding that still cannot be scored counts against the fund and the basis says so; a fund with no holdings at all
/// says that instead.
/// </summary>
public sealed partial class EtfLookThroughReader(
    IFundHoldingsSource holdings,
    ScorecardValuationReader valuation,
    IHoldingListingResolver listings,
    ILogger<EtfLookThroughReader> logger)
{
    public const string UnavailableNote =
        "Holdings for this fund could not be read from Yahoo or an issuer file, so the look-through was not applied: "
        + "the word cannot reach BUY and reads WAIT.";

    /// <summary>
    /// The look-through for <paramref name="fund"/>, or null when the symbol is not an ETF (or the source could not tell),
    /// in which case the caller keeps its single-name behaviour.
    /// </summary>
    public async Task<EtfLookThroughRead?> ReadAsync(
        string fund, ScoreSingleName score, decimal buyShareRequiredPct, CancellationToken ct)
    {
        var lookup = await holdings.GetTopHoldingsAsync(fund, ct);
        if (lookup.Kind != FundKind.Fund)
        {
            return null;
        }

        if (lookup.Holdings.Count == 0)
        {
            return new EtfLookThroughRead(
                new ScorecardLookThrough(
                    ScorecardLookThrough.Unavailable, null, null, 0m, 0m, null, buyShareRequiredPct, [], UnavailableNote),
                null);
        }

        var rows = new List<LookThroughHolding>(lookup.Holdings.Count);
        var weighted = new List<WeightedWord>(lookup.Holdings.Count);
        foreach (var holding in lookup.Holdings)
        {
            var read = await ScoreAsync(fund, holding, score, ct);
            rows.Add(new LookThroughHolding(
                read.Symbol, holding.Name, holding.WeightPct, read.Word?.ToString(), read.FiredRuleId, read.Cash,
                read.Symbol == holding.Symbol ? null : holding.Symbol));
            weighted.Add(new WeightedWord(holding.WeightPct, read.Word, read.Cash));
        }

        var unscored = weighted.Count(w => !w.Cash && w.Word is null or VerdictWord.NotScored);
        var share = LookThroughWeights.BuyWeightSharePct(weighted);
        var avoidShare = LookThroughWeights.AvoidWeightSharePct(weighted);
        var cashWeight = LookThroughWeights.CashWeight(weighted);
        var complete = unscored == 0 && rows.Count >= FundHoldingsLookup.TopCount;
        return new EtfLookThroughRead(
            new ScorecardLookThrough(
                complete ? ScorecardLookThrough.Complete : ScorecardLookThrough.Partial,
                lookup.Source,
                lookup.AsOf,
                LookThroughWeights.Covered(weighted),
                LookThroughWeights.BuyWeight(weighted),
                share,
                buyShareRequiredPct,
                rows,
                complete ? null : PartialNote(rows.Count, weighted.Count(w => w.Cash), unscored),
                avoidShare,
                cashWeight),
            share,
            avoidShare,
            new LookThroughReading(rows.Count, cashWeight));
    }

    private static string PartialNote(int listed, int cashLines, int unscored)
    {
        var notes = new List<string>();
        if (listed < FundHoldingsLookup.TopCount)
        {
            notes.Add($"Only {listed} holdings were listed.");
        }

        if (unscored > 0)
        {
            var of = cashLines == 0 ? $"{listed} listed holdings" : $"{listed - cashLines} listed holdings outside cash";
            notes.Add($"{unscored} of {of} could not be scored and count against the fund.");
        }

        return string.Join(' ', notes);
    }

    private async Task<HoldingRead> ScoreAsync(
        string fund, FundHolding holding, ScoreSingleName score, CancellationToken ct)
    {
        if (holding.Symbol is null)
        {
            return new HoldingRead(null, null, null, NamesCash(holding.Name));
        }

        if (holding.Symbol.Equals(fund, StringComparison.OrdinalIgnoreCase))
        {
            return new HoldingRead(holding.Symbol, null, null, false);
        }

        try
        {
            var symbol = holding.Symbol;
            var read = await valuation.ReadAsync(symbol, ct);
            if (read.Axis.NotApplicable)
            {
                var listing = await listings.ResolveAsync(symbol, holding.Name, ct);
                if (listing.Kind == HoldingListingKind.Cash)
                {
                    return new HoldingRead(symbol, null, null, true);
                }

                if (listing is { Kind: HoldingListingKind.Equity, EquitySymbol: { } equity }
                    && !equity.Equals(symbol, StringComparison.OrdinalIgnoreCase))
                {
                    symbol = equity;
                    read = await valuation.ReadAsync(symbol, ct);
                }
            }

            var card = await score(symbol, read.Axis, read.Sector, read.Industry, read.PeerForwardPes, ct);
            var word = Enum.TryParse<VerdictWord>(card.Verdict.Word, out var parsed) ? parsed : (VerdictWord?)null;
            return new HoldingRead(symbol, word, card.Verdict.FiredRuleId, false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Look-through holding {Holding} of {Fund} could not be scored", LogValue.Escape(holding.Symbol), LogValue.Escape(fund));
            return new HoldingRead(holding.Symbol, null, null, false);
        }
    }

    /// <summary>
    /// Whether a line listed without a symbol is the fund's cash: "cash" is a word of its name, as in "Cash", "Cash &amp;
    /// Other" or "USD Cash". Any other unlisted line, such as a private company or a swap, is an exposure the look-through
    /// cannot score, so it still counts against the fund.
    /// </summary>
    private static bool NamesCash(string? name) =>
        name is not null
        && NonWordRun().Split(name).Any(w => w.Equals("cash", StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex(@"[^\p{L}\p{Nd}]+")]
    private static partial Regex NonWordRun();

    /// <summary>One holding as scored: the listing read (the source's symbol, or its equity listing), its word and rule, or cash.</summary>
    private sealed record HoldingRead(string? Symbol, VerdictWord? Word, string? FiredRuleId, bool Cash);
}
