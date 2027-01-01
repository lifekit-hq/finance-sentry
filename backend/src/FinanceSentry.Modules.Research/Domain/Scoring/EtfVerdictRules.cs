namespace FinanceSentry.Modules.Research.Domain.Scoring;

using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Application.Services.Etf;

/// <summary>
/// What the ETF table reads: the share (percent) of the top-10 weight outside cash whose holdings read BUY or better and
/// the share that read AVOID, null when the holdings could not be read, and the fund's own timing note (carried, never
/// decisive). <see cref="LookThrough"/> says how many holdings were listed and how much of them is cash, so the reasons
/// can name what the shares stand on; null when no holdings were read.
/// </summary>
public sealed record EtfVerdictInputs(
    decimal? BuyWeightSharePct,
    decimal? AvoidWeightSharePct,
    TimingReading Timing,
    LookThroughReading? LookThrough = null);

/// <summary>
/// The small published ETF table, version 2: a fund is read by looking through to its top 10 holdings, each scored by the
/// single-name rules, and the fund gets its word from this ordered list, first match fires, like <see cref="VerdictRules"/>.
/// BUY when more than half of the top-10 weight reads BUY or STRONG BUY, AVOID when more than half reads AVOID, else WAIT.
/// The fund's own trend is a timing note that decides nothing. There is no STRONG BUY rule: an ETF word is capped at BUY. A
/// fund whose holdings could not be read has nothing to look through to and reads WAIT (NOT SCORED when its own trend is
/// unread too): a missing look-through can only lower the word.
/// </summary>
public static class EtfVerdictRules
{
    public const string NoData = "etf_no_data";
    public const string Avoid = "etf_avoid";
    public const string Buy = "etf_buy";
    public const string Otherwise = "etf_otherwise";

    /// <summary>True when <paramref name="verdict"/> came from this table rather than the single-name one.</summary>
    public static bool Reads(Verdict verdict) => verdict.Rules.Any(r => r.Id == NoData);

    public static Verdict Evaluate(EtfVerdictInputs inputs, VerdictOptions options)
    {
        var bar = options.EtfBuyWeightSharePctAbove;
        var rules = new List<VerdictRuleOutcome>
        {
            VerdictRules.Rule(NoData, VerdictWord.NotScored,
                "Neither the fund's own timing note nor its top holdings could be read.",
                VerdictRules.Missing(VerdictAxis.Timing, inputs.Timing.Score),
                VerdictRules.Missing(VerdictAxis.LookThrough, inputs.BuyWeightSharePct)),
            VerdictRules.Rule(Avoid, VerdictWord.Avoid,
                $"More than {VerdictRules.Format(bar)}% of the fund's {ShareBasis(inputs.LookThrough)} reads AVOID.",
                VerdictRules.Compare(VerdictAxis.LookThrough, VerdictOperator.GreaterThan, inputs.AvoidWeightSharePct, bar)
                    with { Subject = ShareSubject(inputs.LookThrough, "AVOID") }),
            VerdictRules.Rule(Buy, VerdictWord.Buy,
                $"More than {VerdictRules.Format(bar)}% of the fund's {ShareBasis(inputs.LookThrough)} reads BUY or STRONG BUY.",
                VerdictRules.Compare(VerdictAxis.LookThrough, VerdictOperator.GreaterThan, inputs.BuyWeightSharePct, bar)
                    with { Subject = ShareSubject(inputs.LookThrough, "BUY or better") }),
            VerdictRules.Rule(Otherwise, VerdictWord.Wait, OtherwiseDescription(inputs, bar)),
        };

        var fired = rules.First(r => r.Matched);
        return new Verdict(
            fired.Word, options.EtfRulesVersion, fired.Id, rules, null, null,
            new VerdictReadings(BusinessReading.Unread("a fund has no business to read"),
                new PriceTagReading(PriceTagClass.Unread, PriceTagBases.None, null, null, null, null, null, null, null, null, null,
                    "a fund is read through its holdings"),
                inputs.Timing,
                inputs.LookThrough));
    }

    /// <summary>
    /// The weight both shares are taken over, in words: the top-10 weight, or the listed weight when the source listed
    /// fewer than ten holdings, and "outside cash" when a money-market line was left out.
    /// </summary>
    public static string ShareBasis(LookThroughReading? reading)
    {
        var weight = reading is { } r && IsShortList(r) ? "listed weight" : "top-10 weight";
        return reading is { CashWeightPct: > 0m } ? $"{weight} outside cash" : weight;
    }

    /// <summary>
    /// What a look-through condition measures, for the rule table: the share of <see cref="ShareBasis"/> reading
    /// <paramref name="reads"/>. Both shares sit on one axis, so without it the AVOID condition would read as the BUY one.
    /// </summary>
    private static string ShareSubject(LookThroughReading? reading, string reads) =>
        $"Share of the {ShareBasis(reading)} reading {reads}";

    /// <summary>Whether the source listed fewer holdings than the ten the look-through reads.</summary>
    public static bool IsShortList(LookThroughReading reading) =>
        reading.ListedHoldings is > 0 and < FundHoldingsLookup.TopCount;

    private static string OtherwiseDescription(EtfVerdictInputs inputs, decimal bar) =>
        inputs.BuyWeightSharePct is null
            ? "No earlier rule matched: its top holdings could not be read, so the look-through was not applied."
            : $"No earlier rule matched: {VerdictRules.Format(inputs.BuyWeightSharePct.Value)}% of its {ShareBasis(inputs.LookThrough)} reads BUY or better and "
              + $"{VerdictRules.Format(inputs.AvoidWeightSharePct ?? 0m)}% reads AVOID (more than {VerdictRules.Format(bar)}% of either is needed).";
}
