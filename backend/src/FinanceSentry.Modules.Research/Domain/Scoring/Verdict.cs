namespace FinanceSentry.Modules.Research.Domain.Scoring;

/// <summary>
/// The verdict vocabulary (spec 726 OQ-3). <see cref="NotScored"/> is the non-verdict: the scorecard
/// has nothing to read, or the name sits outside the v1 universe (a single equity, or an ETF read by look-through).
/// </summary>
public enum VerdictWord
{
    StrongBuy,
    Buy,
    Wait,
    Avoid,
    NotScored,
}

/// <summary>
/// The reading a verdict condition reads. <see cref="LookThrough"/> is the share of an ETF's top-10 weight with a given
/// word; only the ETF rule table (<see cref="EtfVerdictRules"/>) reads it. <see cref="Universe"/> is the outside-the-universe test.
/// </summary>
public enum VerdictAxis
{
    Business,
    PriceTag,
    Timing,
    Universe,
    LookThrough,
}

/// <summary>
/// How a condition compares a reading with its threshold. <see cref="IsMissing"/> makes an unread reading an explicit
/// rule, never a mid value (spec 726 FR-008). <see cref="IsOneOf"/> takes a threshold of names joined with <c>|</c>.
/// </summary>
public enum VerdictOperator
{
    LessThan,
    GreaterThan,
    AtLeast,
    AtMost,
    Is,
    IsNot,
    IsOneOf,
    IsMissing,
}

/// <summary>
/// The readings the single-name rules (version 3) decide from: whether valuation applies at all, the Business reading,
/// the price tag and the timing note. The word comes from Business and the price tag only; timing is carried so the
/// table can say it was read and decided nothing.
/// </summary>
public sealed record VerdictInputs(
    bool ValuationNotApplicable,
    BusinessReading Business,
    PriceTagReading PriceTag,
    TimingReading Timing);

/// <summary>
/// The readings a verdict was decided from, kept with it so its reasons and its stored row carry them.
/// <see cref="LookThrough"/> is set on an ETF verdict only.
/// </summary>
public sealed record VerdictReadings(
    BusinessReading Business, PriceTagReading PriceTag, TimingReading Timing, LookThroughReading? LookThrough = null);

/// <summary>
/// What an ETF's look-through read beside its shares, so its reasons can say what the shares stand on:
/// <see cref="ListedHoldings"/> is how many holdings the source listed (cash lines included; fewer than ten is a short
/// list), <see cref="CashWeightPct"/> the weight of the money-market lines in percent of the fund, left out of both shares.
/// </summary>
public sealed record LookThroughReading(int ListedHoldings, decimal CashWeightPct);

/// <summary>The yardsticks the valuation axis's premium can read; facts beside the price tag, not read by the rules.</summary>
public static class PriceLenses
{
    /// <summary>The trailing P/E against the ticker's own five-year average.</summary>
    public const string OwnHistory = "own_history";

    /// <summary>The forward P/E against the median of its peers.</summary>
    public const string Peers = "peers";
}

/// <summary>
/// Why a WAIT waits, in a code and a short label. Every rule that returns WAIT names one, so a WAIT is never a
/// bare word.
/// </summary>
public static class WaitReasons
{
    public const string BusinessUnread = "business_unread";
    public const string BusinessMiddling = "business_middling";
    public const string PriceUnread = "price_unread";
    public const string Rich = "rich";
    public const string ShortOfBuyBar = "short_of_buy_bar";

    public static string? Label(string? reason) => reason switch
    {
        BusinessUnread => "Business not read",
        BusinessMiddling => "Business middling",
        PriceUnread => "Price tag not read",
        Rich => "Price is rich",
        ShortOfBuyBar => "Short of the BUY bar",
        _ => null,
    };
}

/// <summary>
/// One threshold test inside a rule, with the value it read. Values are invariant-culture strings so a
/// reader can show and re-check them without the evaluator: <see cref="Actual"/> is null when the axis
/// is missing. <see cref="Subject"/> names what the condition measures where its axis reads more than one value (the
/// ETF table's BUY and AVOID shares are both <see cref="VerdictAxis.LookThrough"/>); null where the axis says it.
/// </summary>
public sealed record VerdictCondition(
    VerdictAxis Axis,
    VerdictOperator Operator,
    string? Threshold,
    string? Actual,
    bool Met,
    string? Subject = null);

/// <summary>One row of the ordered decision list, evaluated against this scorecard.</summary>
public sealed record VerdictRuleOutcome(
    string Id,
    VerdictWord Word,
    string Description,
    IReadOnlyList<VerdictCondition> Conditions,
    bool Matched,
    string? WaitReason = null);

/// <summary>
/// A verdict word with the rule table that produced it: the rules version, the first rule that matched
/// (the one that fired) and every rule's outcome in order (spec 726 FR-005/FR-006). Never a number
/// (FR-007). <see cref="WaitReason"/> is the named reason of a WAIT (a <see cref="WaitReasons"/> code), null for
/// every other word; <see cref="PriceLens"/> is what the price tag rests on (a <see cref="PriceTagBases"/> code), null when
/// it read nothing. <see cref="Readings"/> are the readings the word was decided from.
/// </summary>
public sealed record Verdict(
    VerdictWord Word,
    int RulesVersion,
    string FiredRuleId,
    IReadOnlyList<VerdictRuleOutcome> Rules,
    string? WaitReason = null,
    string? PriceLens = null,
    VerdictReadings? Readings = null);
