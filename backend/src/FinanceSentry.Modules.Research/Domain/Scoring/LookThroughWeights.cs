namespace FinanceSentry.Modules.Research.Domain.Scoring;

/// <summary>
/// One top holding's weight in the fund (percent) and the word the single-name rules gave it, null when it was not
/// scored. <see cref="Cash"/> marks a money-market line: the fund's cash, which has no word to read.
/// </summary>
public readonly record struct WeightedWord(decimal WeightPct, VerdictWord? Word, bool Cash = false);

/// <summary>
/// The look-through arithmetic (issue #1324): of the top-10 weight listed, how much sits in holdings reading BUY or
/// better. The denominator is the listed weight outside cash: a holding that could not be scored counts against the fund
/// rather than dropping out of the sum, so a gap can only lower the share, while a money-market line is the fund's cash,
/// neither for nor against it, and stays out of both shares.
/// </summary>
public static class LookThroughWeights
{
    private const decimal PercentScale = 100m;
    private const int Decimals = 1;

    /// <summary>Whether a word counts as "BUY or better".</summary>
    public static bool ReadsBuyOrBetter(VerdictWord? word) => word is VerdictWord.Buy or VerdictWord.StrongBuy;

    /// <summary>Weight (percent) of the listed holdings reading AVOID.</summary>
    public static decimal AvoidWeight(IEnumerable<WeightedWord> holdings) =>
        holdings.Where(h => !h.Cash && h.Word == VerdictWord.Avoid).Sum(h => h.WeightPct);

    /// <summary>The AVOID share of the listed weight outside cash in percent (one decimal); null when there is none.</summary>
    public static decimal? AvoidWeightSharePct(IReadOnlyCollection<WeightedWord> holdings)
    {
        var scored = OutsideCash(holdings);
        return scored <= 0m
            ? null
            : decimal.Round(AvoidWeight(holdings) / scored * PercentScale, Decimals);
    }

    /// <summary>Total weight (percent) of the listed holdings, cash included: how much of the fund the list covers.</summary>
    public static decimal Covered(IEnumerable<WeightedWord> holdings) => holdings.Sum(h => h.WeightPct);

    /// <summary>Weight (percent) of the listed money-market lines.</summary>
    public static decimal CashWeight(IEnumerable<WeightedWord> holdings) => holdings.Where(h => h.Cash).Sum(h => h.WeightPct);

    /// <summary>Weight (percent) of the listed holdings outside cash: the denominator of both shares.</summary>
    public static decimal OutsideCash(IEnumerable<WeightedWord> holdings) => holdings.Where(h => !h.Cash).Sum(h => h.WeightPct);

    /// <summary>Weight (percent) of the listed holdings reading BUY or better.</summary>
    public static decimal BuyWeight(IEnumerable<WeightedWord> holdings) =>
        holdings.Where(h => !h.Cash && ReadsBuyOrBetter(h.Word)).Sum(h => h.WeightPct);

    /// <summary>
    /// The BUY-or-better share of the listed weight outside cash in percent (one decimal); null when nothing outside cash
    /// is listed, since there is then nothing to look through to.
    /// </summary>
    public static decimal? BuyWeightSharePct(IReadOnlyCollection<WeightedWord> holdings)
    {
        var scored = OutsideCash(holdings);
        return scored <= 0m
            ? null
            : decimal.Round(BuyWeight(holdings) / scored * PercentScale, Decimals);
    }
}
