namespace FinanceSentry.Modules.Research.Domain.Scoring;

using FinanceSentry.Modules.Research.Application.Services;

/// <summary>
/// What the ETF table reads: the share (percent) of the top-10 weight whose holdings read BUY or better and the share that
/// read AVOID, null when the holdings could not be read, and the fund's own timing note (carried, never decisive).
/// </summary>
public sealed record EtfVerdictInputs(
    decimal? BuyWeightSharePct,
    decimal? AvoidWeightSharePct,
    TimingReading Timing);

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
                $"More than {VerdictRules.Format(bar)}% of the fund's top-10 weight reads AVOID.",
                VerdictRules.Compare(VerdictAxis.LookThrough, VerdictOperator.GreaterThan, inputs.AvoidWeightSharePct, bar)),
            VerdictRules.Rule(Buy, VerdictWord.Buy,
                $"More than {VerdictRules.Format(bar)}% of the fund's top-10 weight reads BUY or STRONG BUY.",
                VerdictRules.Compare(VerdictAxis.LookThrough, VerdictOperator.GreaterThan, inputs.BuyWeightSharePct, bar)),
            VerdictRules.Rule(Otherwise, VerdictWord.Wait, OtherwiseDescription(inputs, bar)),
        };

        var fired = rules.First(r => r.Matched);
        return new Verdict(
            fired.Word, options.EtfRulesVersion, fired.Id, rules, null, null,
            new VerdictReadings(BusinessReading.Unread("a fund has no business to read"),
                new PriceTagReading(PriceTagClass.Unread, PriceTagBases.None, null, null, null, null, null, null, null, null, null,
                    "a fund is read through its holdings"),
                inputs.Timing));
    }

    private static string OtherwiseDescription(EtfVerdictInputs inputs, decimal bar) =>
        inputs.BuyWeightSharePct is null
            ? "No earlier rule matched: its top holdings could not be read, so the look-through was not applied."
            : $"No earlier rule matched: {VerdictRules.Format(inputs.BuyWeightSharePct.Value)}% of its top-10 weight reads BUY or better and "
              + $"{VerdictRules.Format(inputs.AvoidWeightSharePct ?? 0m)}% reads AVOID (more than {VerdictRules.Format(bar)}% of either is needed).";
}
