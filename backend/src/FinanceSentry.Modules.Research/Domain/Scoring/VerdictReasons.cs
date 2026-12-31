namespace FinanceSentry.Modules.Research.Domain.Scoring;

using System.Globalization;

/// <summary>How one reading stands against the bars the verdict rules read.</summary>
public enum VerdictReasonStatus
{
    /// <summary>The reading clears the bar the rules set for it.</summary>
    Pass,

    /// <summary>The reading was read and falls short of a bar.</summary>
    Fail,

    /// <summary>The reading has nothing to read (spec 726 FR-008): an unread reading can only lower a word.</summary>
    Missing,

    /// <summary>The rules do not apply to this name at all (outside the v1 universe), or the reading is a note that decides nothing.</summary>
    NotApplicable,
}

/// <summary>
/// One fact behind the word, as a sentence: the reading, the value the rules read and the bar it was held against.
/// <see cref="Decisive"/> marks a reading the fired rule itself tested.
/// </summary>
public sealed record VerdictReason(string Axis, VerdictReasonStatus Status, string Text, bool Decisive);

/// <summary>
/// The reasons for a verdict word and the line saying what would turn it into BUY. <see cref="TurnsBuyWhen"/>
/// is null when the word is already BUY or better, or when the name is not scored at all.
/// </summary>
public sealed record VerdictExplanation(IReadOnlyList<VerdictReason> Reasons, string? TurnsBuyWhen)
{
    /// <summary>A short note on the word; null for every verdict of rules version 3 (no word rests on the trend alone any more).</summary>
    public string? Note { get; init; }
}

/// <summary>
/// Explains a <see cref="Verdict"/> in words, deterministically (spec 726 US2): every number and bar comes from the rule
/// table and readings the evaluator already returned, so the text can never disagree with the word and carries no
/// model-written copy. A scored single name gets one reason per reading (Business, price tag, timing); a name outside the v1
/// universe gets the single reason that the rules do not apply.
/// </summary>
public static class VerdictReasons
{
    private const string UniverseText = "Not a single equity: valuation does not apply, so the rules do not score it.";

    public static VerdictExplanation Explain(Verdict verdict)
    {
        if (EtfVerdictRules.Reads(verdict))
        {
            return ExplainEtf(verdict);
        }

        if (verdict.FiredRuleId == VerdictRules.OutsideUniverse || verdict.Readings is null)
        {
            return new VerdictExplanation(
                [new VerdictReason(nameof(VerdictAxis.Universe), VerdictReasonStatus.NotApplicable, UniverseText, true)],
                null);
        }

        var readings = verdict.Readings;
        var fired = verdict.Rules.First(r => r.Id == verdict.FiredRuleId);
        var bars = Bars.Read(verdict);
        var reasons = new[]
        {
            BusinessReason(readings.Business, bars, Decisive(fired, VerdictAxis.Business)),
            PriceTagReason(readings.PriceTag, Decisive(fired, VerdictAxis.PriceTag)),
            TimingReason(readings.Timing),
        };

        var turnsBuy = verdict.Word is VerdictWord.Wait or VerdictWord.Avoid ? TurnsBuyWhen(readings, bars) : null;
        return new VerdictExplanation(reasons, turnsBuy);
    }

    private static VerdictExplanation ExplainEtf(Verdict verdict)
    {
        var fired = verdict.Rules.First(r => r.Id == verdict.FiredRuleId);
        var buy = verdict.Rules.First(r => r.Id == EtfVerdictRules.Buy).Conditions[0];
        var avoid = verdict.Rules.First(r => r.Id == EtfVerdictRules.Avoid).Conditions[0];
        var bar = Dec(buy.Threshold) ?? 0m;
        var buyShare = Dec(buy.Actual);
        var avoidShare = Dec(avoid.Actual);
        var reading = verdict.Readings!.LookThrough;
        var basis = EtfVerdictRules.ShareBasis(reading);

        var (status, text) = buyShare switch
        {
            null when reading is { ListedHoldings: > 0 } => (VerdictReasonStatus.Missing,
                "Look-through: every listed holding is cash, so there is nothing to look through to and BUY is out of reach."),
            null => (VerdictReasonStatus.Missing,
                "Look-through: the fund's top holdings could not be read, so BUY is out of reach."),
            { } share when share > bar => (VerdictReasonStatus.Pass,
                $"{Plain(share)}% of the {basis} reads BUY or better, above the {Plain(bar)}% BUY needs."),
            { } share when avoidShare > bar => (VerdictReasonStatus.Fail,
                $"{Plain(avoidShare.Value)}% of the {basis} reads AVOID, above the {Plain(bar)}% that makes the fund AVOID."),
            { } share => (VerdictReasonStatus.Fail,
                $"{Plain(share)}% of the {basis} reads BUY or better; BUY needs more than {Plain(bar)}%."),
        };
        var reasons = new[]
        {
            new VerdictReason(nameof(VerdictAxis.LookThrough), status, text + ShortListNote(reading), Decisive(fired, VerdictAxis.LookThrough)),
            TimingReason(verdict.Readings.Timing, "Fund timing"),
        };

        var turnsBuy = verdict.Word is VerdictWord.Wait or VerdictWord.Avoid
            ? buyShare is null
                ? $"the fund's top holdings can be read and more than {Plain(bar)}% of their weight reads BUY or better"
                : $"more than {Plain(bar)}% of the {basis} reads BUY or better (reads {Plain(buyShare.Value)}%)"
            : null;
        return new VerdictExplanation(reasons, turnsBuy);
    }

    // A share over three holdings reads very differently from one over ten, so the verdict says the list was short.
    private static string ShortListNote(LookThroughReading? reading) =>
        reading is { } r && EtfVerdictRules.IsShortList(r)
            ? $" The source lists only {r.ListedHoldings} {(r.ListedHoldings == 1 ? "holding" : "holdings")}, not the top 10."
            : string.Empty;

    private static decimal? Dec(string? text) =>
        decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : null;

    private static bool Decisive(VerdictRuleOutcome fired, VerdictAxis axis) => fired.Conditions.Any(c => c.Axis == axis);

    private static VerdictReason BusinessReason(BusinessReading business, Bars bars, bool decisive)
    {
        var (status, text) = business.Score switch
        {
            null => (VerdictReasonStatus.Missing,
                $"Business: not read ({business.UnreadReason ?? "no checks"}), so no word above WAIT is possible."),
            { } s when s < bars.AvoidBelow => (VerdictReasonStatus.Fail,
                $"Business {s} is below the AVOID line of {bars.AvoidBelow}.{Capped(business)}"),
            { } s when s < bars.BuyAtLeast => (VerdictReasonStatus.Fail,
                $"Business {s} is below the BUY bar of {bars.BuyAtLeast}.{Capped(business)}"),
            { } s when s >= bars.StrongAtLeast => (VerdictReasonStatus.Pass,
                $"Business {s} clears the BUY bar of {bars.BuyAtLeast} and the STRONG BUY bar of {bars.StrongAtLeast}."),
            { } s => (VerdictReasonStatus.Pass, $"Business {s} clears the BUY bar of {bars.BuyAtLeast}."),
        };
        return new VerdictReason(nameof(VerdictAxis.Business), status, text, decisive);
    }

    private static string Capped(BusinessReading business) => business.CapReason switch
    {
        BusinessScorer.StrengthFailedCap => " It was held below 50 because the Strength check failed.",
        BusinessScorer.CashBurnCap => " It was held below 50 because the company burns cash with no profit.",
        _ => string.Empty,
    };

    private static VerdictReason PriceTagReason(PriceTagReading tag, bool decisive)
    {
        var (status, text) = tag.Class switch
        {
            PriceTagClass.Unread => (VerdictReasonStatus.Missing, $"Price tag: not read ({tag.Reason}), so no word above WAIT is possible."),
            PriceTagClass.Rich => (VerdictReasonStatus.Fail,
                $"Price tag Rich: {tag.Reason}."),
            PriceTagClass.Cheap => (VerdictReasonStatus.Pass, $"Price tag Cheap: {tag.Reason}."),
            _ => (VerdictReasonStatus.Pass, $"Price tag Fair: {tag.Reason}."),
        };
        return new VerdictReason(nameof(VerdictAxis.PriceTag), status, text, decisive);
    }

    private static VerdictReason TimingReason(TimingReading timing, string label = "Timing") =>
        new(nameof(VerdictAxis.Timing), VerdictReasonStatus.NotApplicable,
            $"{label}: {timing.Reason} A timing note decides no word.", false);

    /// <summary>What has to change for the BUY rules to fire: each bar the name misses today.</summary>
    private static string? TurnsBuyWhen(VerdictReadings readings, Bars bars)
    {
        var needs = new List<string>();
        if (readings.Business.Score is null)
        {
            needs.Add("Business can be read");
        }
        else if (readings.Business.Score < bars.BuyAtLeast)
        {
            needs.Add($"Business reaches {bars.BuyAtLeast} (reads {readings.Business.Score})");
        }

        if (readings.PriceTag.Class == PriceTagClass.Unread)
        {
            needs.Add("the price tag can be read");
        }
        else if (readings.PriceTag.Class == PriceTagClass.Rich)
        {
            needs.Add(readings.PriceTag.TurnsBuyBelow is { } below
                ? $"the price falls below {Plain(below)} (reads {Plain(readings.PriceTag.Price ?? 0m)})"
                : "the price falls to Fair or Cheap");
        }

        return needs.Count == 0 ? null : string.Join(" and ", needs);
    }

    private static string Plain(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>The bars, lifted out of the rule table by rule id (never by position).</summary>
    private sealed record Bars(int AvoidBelow, int BuyAtLeast, int StrongAtLeast)
    {
        public static Bars Read(Verdict verdict) => new(
            Threshold(verdict, VerdictRules.WeakBusiness, 0),
            Threshold(verdict, VerdictRules.Buy, 0),
            Threshold(verdict, VerdictRules.StrongBuy, 0));

        private static int Threshold(Verdict verdict, string ruleId, int condition) =>
            int.TryParse(
                verdict.Rules.First(r => r.Id == ruleId).Conditions[condition].Threshold,
                NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
                ? v
                : 0;
    }
}
