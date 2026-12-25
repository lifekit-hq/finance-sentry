namespace FinanceSentry.Modules.Research.Domain.Scoring;

using System.Globalization;
using FinanceSentry.Modules.Research.Application.Services;

/// <summary>
/// The verdict decision list, rules version 3: an ordered list of rules, each a conjunction of reading conditions, where
/// the first rule that matches fires. The word comes from two readings, Business and the price tag, and from nothing
/// else: the trend is a timing note (<see cref="TimingReading"/>) that never decides it. Pure and deterministic: the same
/// readings and the same <see cref="VerdictOptions"/> always give the same word (FR-005). Every rule is evaluated and
/// returned so the drill-down shows the whole table, not only the winner (FR-006). There are no points and no weights:
/// a word is never derived from a sum of readings (019 FR-007 as amended).
/// </summary>
/// <remarks>
/// An unread reading is explicit (FR-008): <see cref="VerdictOperator.IsMissing"/> tests for it, and a comparison against
/// an unread reading is never met, so an unread reading can only lower a word. A stale price makes the price tag unread
/// (<see cref="PriceTagScorer"/>), so a stale price can only give WAIT.
/// </remarks>
public static class VerdictRules
{
    public const string OutsideUniverse = "outside_universe";
    public const string NoAxisData = "no_axis_data";
    public const string WeakBusiness = "weak_business";
    public const string BusinessUnread = "business_unread";
    public const string BusinessMiddling = "business_middling";
    public const string PriceUnread = "price_unread";
    public const string Rich = "rich";
    public const string StrongBuy = "strong_buy";
    public const string Buy = "buy";
    public const string Otherwise = "otherwise";

    /// <summary>Threshold token of the outside-universe condition.</summary>
    public const string NotApplicable = "not_applicable";

    /// <summary>Actual token when the valuation axis applies.</summary>
    public const string Applicable = "applicable";

    public static Verdict Evaluate(VerdictInputs inputs, VerdictOptions options)
    {
        var business = inputs.Business.Score;
        var priceTag = inputs.PriceTag.Class;
        var rules = new List<VerdictRuleOutcome>
        {
            Rule(OutsideUniverse, VerdictWord.NotScored,
                "Outside the v1 universe: valuation does not apply, so this is not a single equity.",
                ValuationApplies(inputs)),
            Rule(NoAxisData, VerdictWord.NotScored,
                "Nothing to read: Business, the price tag and the timing note are all unread.",
                Missing(VerdictAxis.Business, business),
                PriceTagIs(VerdictOperator.Is, priceTag, PriceTagClass.Unread),
                Missing(VerdictAxis.Timing, inputs.Timing.Score)),
            Rule(WeakBusiness, VerdictWord.Avoid,
                $"Business below {options.AvoidBusinessBelow}: the business is weak, whatever the price.",
                Compare(VerdictAxis.Business, VerdictOperator.LessThan, business, options.AvoidBusinessBelow)),
            Rule(BusinessUnread, VerdictWord.Wait,
                $"Business could not be read ({inputs.Business.UnreadReason ?? "no checks"}), so no word above WAIT is possible.",
                WaitReasons.BusinessUnread,
                Missing(VerdictAxis.Business, business)),
            Rule(BusinessMiddling, VerdictWord.Wait,
                $"Business {options.AvoidBusinessBelow} to {options.BuyBusinessAtLeast - 1}: not weak, but short of the BUY bar of {options.BuyBusinessAtLeast}.",
                WaitReasons.BusinessMiddling,
                Compare(VerdictAxis.Business, VerdictOperator.AtLeast, business, options.AvoidBusinessBelow),
                Compare(VerdictAxis.Business, VerdictOperator.LessThan, business, options.BuyBusinessAtLeast)),
            Rule(PriceUnread, VerdictWord.Wait,
                $"The price tag could not be read ({inputs.PriceTag.Reason}), so no word above WAIT is possible.",
                WaitReasons.PriceUnread,
                PriceTagIs(VerdictOperator.Is, priceTag, PriceTagClass.Unread)),
            Rule(Rich, VerdictWord.Wait,
                inputs.PriceTag.TurnsBuyBelow is { } below
                    ? $"The price is Rich: {inputs.PriceTag.Reason}. It turns BUY below {Format(below)}."
                    : $"The price is Rich: {inputs.PriceTag.Reason}.",
                WaitReasons.Rich,
                PriceTagIs(VerdictOperator.Is, priceTag, PriceTagClass.Rich)),
            Rule(StrongBuy, VerdictWord.StrongBuy,
                $"Business at least {options.StrongBuyBusinessAtLeast} and the price Cheap: {inputs.PriceTag.Reason}.",
                Compare(VerdictAxis.Business, VerdictOperator.AtLeast, business, options.StrongBuyBusinessAtLeast),
                PriceTagIs(VerdictOperator.Is, priceTag, PriceTagClass.Cheap)),
            Rule(Buy, VerdictWord.Buy,
                $"Business at least {options.BuyBusinessAtLeast} and the price Cheap or Fair: {inputs.PriceTag.Reason}.",
                Compare(VerdictAxis.Business, VerdictOperator.AtLeast, business, options.BuyBusinessAtLeast),
                PriceTagIs(VerdictOperator.IsOneOf, priceTag, PriceTagClass.Cheap, PriceTagClass.Fair)),
            Rule(Otherwise, VerdictWord.Wait, "No earlier rule matched.", WaitReasons.ShortOfBuyBar),
        };

        var fired = rules.First(r => r.Matched);
        return new Verdict(
            fired.Word, options.RulesVersion, fired.Id, rules, fired.WaitReason,
            inputs.PriceTag.Basis == PriceTagBases.None ? null : inputs.PriceTag.Basis,
            new VerdictReadings(inputs.Business, inputs.PriceTag, inputs.Timing));
    }

    internal static VerdictRuleOutcome Rule(string id, VerdictWord word, string description, params VerdictCondition[] conditions) =>
        new(id, word, description, conditions, conditions.All(c => c.Met));

    private static VerdictRuleOutcome Rule(
        string id, VerdictWord word, string description, string waitReason, params VerdictCondition[] conditions) =>
        new(id, word, description, conditions, conditions.All(c => c.Met), waitReason);

    private static VerdictCondition ValuationApplies(VerdictInputs inputs) =>
        new(VerdictAxis.Universe, VerdictOperator.Is, NotApplicable,
            inputs.ValuationNotApplicable ? NotApplicable : Applicable,
            inputs.ValuationNotApplicable);

    internal static VerdictCondition Missing<T>(VerdictAxis axis, T? value)
        where T : struct =>
        new(axis, VerdictOperator.IsMissing, null, Format(value), value is null);

    private static VerdictCondition PriceTagIs(VerdictOperator op, PriceTagClass actual, params PriceTagClass[] expected)
    {
        var met = op == VerdictOperator.IsNot ? !expected.Contains(actual) : expected.Contains(actual);
        return new VerdictCondition(
            VerdictAxis.PriceTag, op, string.Join('|', expected), actual.ToString(), met);
    }

    internal static VerdictCondition Compare(VerdictAxis axis, VerdictOperator op, decimal? actual, decimal threshold)
    {
        var met = actual is { } value && op switch
        {
            VerdictOperator.LessThan => value < threshold,
            VerdictOperator.GreaterThan => value > threshold,
            VerdictOperator.AtLeast => value >= threshold,
            VerdictOperator.AtMost => value <= threshold,
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Not a comparison operator."),
        };
        return new VerdictCondition(axis, op, Format(threshold), Format(actual), met);
    }

    internal static string? Format<T>(T? value)
        where T : struct =>
        value is IFormattable formattable ? formattable.ToString(null, CultureInfo.InvariantCulture) : value?.ToString();

    internal static string Format(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
