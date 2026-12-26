namespace FinanceSentry.Modules.Research.Application.Services;

/// <summary>
/// Thresholds of the verdict decision list (spec 726 OQ-4), bound from configuration (section
/// <c>Verdict</c>). The timing note reads the regime-adjusted structure score (OQ-8). Any
/// change to a threshold or to the rule order bumps <see cref="RulesVersion"/>, so every verdict names
/// the table that produced it (FR-006).
/// </summary>
public sealed class VerdictOptions
{
    public const string SectionName = "Verdict";

    /// <summary>Version of the rule table; carried on every verdict.</summary>
    public int RulesVersion { get; set; } = 3;

    /// <summary>Business below this is AVOID: the business is weak.</summary>
    public int AvoidBusinessBelow { get; set; } = 30;

    /// <summary>Business at or above this is needed for BUY; below it (and at or above <see cref="AvoidBusinessBelow"/>) the word is WAIT.</summary>
    public int BuyBusinessAtLeast { get; set; } = 50;

    /// <summary>Business at or above this, with the price tag Cheap, is STRONG BUY.</summary>
    public int StrongBuyBusinessAtLeast { get; set; } = 70;

    /// <summary>A failed Strength check, or cash burn with no profit, holds Business at this value or below (one under the BUY bar).</summary>
    public int CappedBusinessMax { get; set; } = 49;

    /// <summary>Fewer scored Business checks than this leaves Business unread.</summary>
    public int MinBusinessChecks { get; set; } = 3;

    /// <summary>The price tag reads Cheap at or below this share of the fair-value low (0.8 = 20% below).</summary>
    public decimal CheapAtOrBelowFairLowShare { get; set; } = 0.8m;

    /// <summary>The price tag reads Rich at or above this share of the fair-value high (1.2 = 20% above).</summary>
    public decimal RichAtOrAboveFairHighShare { get; set; } = 1.2m;

    /// <summary>
    /// The DCF and the peer comparison disagree widely, and the price tag reads their range as unread, when the higher
    /// end is more than this multiple of the lower end.
    /// </summary>
    public decimal ModelsDisagreeAboveRatio { get; set; } = 2m;

    /// <summary>The own-history P/E fallback reads Rich above this premium (percent) and Cheap below its negative.</summary>
    public decimal OwnHistoryBandPct { get; set; } = 20m;

    /// <summary>The timing note reads "falling" when the adjusted structure score is below this.</summary>
    public int TimingFallingBelow { get; set; } = 30;

    /// <summary>
    /// Peers with a positive forward P/E needed before the peer median counts as a price lens; fewer and the
    /// lens is missing, never a median of one or two names.
    /// </summary>
    public int MinPeersForPriceLens { get; set; } = 3;

    /// <summary>UTC hour and minute of the daily recording of every held and watchlist share's verdict.</summary>
    public int RecordingHourUtc { get; set; } = 2;

    public int RecordingMinuteUtc { get; set; } = 30;

    /// <summary>The Business checks' scales and failure bars, each cited in <see cref="BusinessThresholds"/>.</summary>
    public BusinessThresholds Business { get; set; } = new();

    /// <summary>
    /// Names of the Business scales whose anchors cannot be walked. The configuration binder appends configured array
    /// items to a property's default array, so a one-sided override leaves unequal lengths; start-up refuses that.
    /// </summary>
    public IReadOnlyList<string> MalformedScales() =>
        typeof(BusinessThresholds).GetProperties()
            .Where(p => p.PropertyType == typeof(ScoreScale))
            .Where(p => !((ScoreScale)p.GetValue(Business)!).IsWellFormed())
            .Select(p => p.Name)
            .ToList();

    /// <summary>Version of the ETF rule table (<c>EtfVerdictRules</c>), carried on an ETF verdict.</summary>
    public int EtfRulesVersion { get; set; } = 2;

    /// <summary>
    /// More than this share (percent) of an ETF's top-10 weight must read BUY or better for the fund to read BUY, or
    /// read AVOID for the fund to read AVOID ("most of the top-10 weight").
    /// </summary>
    public decimal EtfBuyWeightSharePctAbove { get; set; } = 50m;
}

/// <summary>
/// A piecewise-linear scale from a measured value to a 0 to 100 score: <see cref="Values"/> ascend and
/// <see cref="Scores"/> give the score at each; beyond the ends the end score holds. A falling scale (lower is better)
/// lists falling scores.
/// </summary>
public sealed class ScoreScale
{
    public decimal[] Values { get; set; } = [];

    public decimal[] Scores { get; set; } = [];

    public ScoreScale()
    {
    }

    public ScoreScale(decimal[] values, decimal[] scores)
    {
        Values = values;
        Scores = scores;
    }

    /// <summary>True when the anchors can be walked: the same count of values and scores, at least one, values strictly rising.</summary>
    public bool IsWellFormed()
    {
        if (Values.Length == 0 || Values.Length != Scores.Length)
        {
            return false;
        }

        for (var i = 1; i < Values.Length; i++)
        {
            if (Values[i] <= Values[i - 1])
            {
                return false;
            }
        }

        return true;
    }

    public decimal Score(decimal value)
    {
        if (value <= Values[0])
        {
            return Scores[0];
        }

        for (var i = 1; i < Values.Length; i++)
        {
            if (value <= Values[i])
            {
                var span = Values[i] - Values[i - 1];
                return Scores[i - 1] + ((value - Values[i - 1]) / span * (Scores[i] - Scores[i - 1]));
            }
        }

        return Scores[^1];
    }
}

/// <summary>
/// The Business checks' scales and failure bars (decision C9: each threshold is cited from a public source; the score each
/// anchor maps to is this app's choice, the anchor value is the source's).
/// <list type="bullet">
/// <item>Operating and free-cash-flow margin: 10% reads 50, about the median US company's operating margin in Damodaran's
/// "Margins by Sector (US)" (pages.stern.nyu.edu/~adamodar/New_Home_Page/datafile/margin.html); 20% reads 100.</item>
/// <item>Return on invested capital: 8% reads 50, the average US cost of capital in Damodaran's "Cost of Capital by Sector
/// (US)" (datafile/wacc.html), since a return below the cost of capital destroys value; 15% reads 100.</item>
/// <item>Growth: 5% reads 50, about long-run US nominal GDP growth (CBO, Budget and Economic Outlook), the pace Damodaran
/// caps lasting growth at; 20% reads 100.</item>
/// <item>Net debt over EBITDA: the bars of S&amp;P's corporate methodology (Ratios and Adjustments, financial risk profile):
/// below 1.5 minimal, 2 modest, 3 intermediate, 4 significant, 5 aggressive and above 5 highly leveraged.</item>
/// <item>Interest cover (operating income over interest expense): Damodaran's synthetic-rating table (datafile/ratings.html):
/// above 8.5 AAA, about 2.5 the BBB floor of investment grade, below 1.5 B2 or lower.</item>
/// <item>Dilution: change in the diluted share count per year; Pontiff and Woodgate (2008, Journal of Finance, "Share
/// Issuance and Cross-Sectional Returns") find heavy issuers lag, and Piotroski (2000, Journal of Accounting Research) counts
/// any issuance as a weakness.</item>
/// </list>
/// </summary>
public sealed class BusinessThresholds
{
    public ScoreScale OperatingMarginPct { get; set; } = new([0m, 10m, 20m], [0m, 50m, 100m]);

    public ScoreScale FreeCashFlowMarginPct { get; set; } = new([0m, 10m, 20m], [0m, 50m, 100m]);

    public ScoreScale ReturnOnCapitalPct { get; set; } = new([0m, 8m, 15m], [0m, 50m, 100m]);

    /// <summary>Return on equity stands in for return on invested capital for a bank or insurer, whose debt is its raw material.</summary>
    public ScoreScale ReturnOnEquityPct { get; set; } = new([0m, 10m, 20m], [0m, 50m, 100m]);

    public ScoreScale RevenueGrowthPct { get; set; } = new([-10m, 0m, 5m, 10m, 20m], [0m, 30m, 50m, 75m, 100m]);

    public ScoreScale EpsGrowthPct { get; set; } = new([-10m, 0m, 5m, 10m, 20m], [0m, 30m, 50m, 75m, 100m]);

    /// <summary>Gross margin level, percent; 50% reads 100 (the scale the fundamentals scorer has always used).</summary>
    public ScoreScale GrossMarginPct { get; set; } = new([0m, 50m], [0m, 100m]);

    /// <summary>Gross margin change, in percentage points over a year; zero reads 50 (the scorer's existing scale).</summary>
    public ScoreScale GrossMarginTrendPoints { get; set; } = new([-16.67m, 0m, 16.67m], [0m, 50m, 100m]);

    public ScoreScale NetDebtToEbitda { get; set; } = new([0m, 1.5m, 2m, 3m, 4m, 5m, 6m], [100m, 90m, 75m, 55m, 35m, 15m, 0m]);

    public ScoreScale InterestCover { get; set; } = new([0.8m, 1.5m, 2.5m, 4.25m, 8.5m], [0m, 25m, 50m, 75m, 100m]);

    /// <summary>Annual change of the diluted share count, percent; buybacks read high, heavy issuance reads 0.</summary>
    public ScoreScale ShareCountChangePctPerYear { get; set; } = new([-2m, 0m, 2m, 5m, 8m], [100m, 80m, 50m, 15m, 0m]);

    /// <summary>Strength fails when net debt over EBITDA is at or above this (S&amp;P's "highly leveraged" line).</summary>
    public decimal StrengthFailsAtNetDebtToEbitda { get; set; } = 5m;

    /// <summary>Strength fails when interest cover is below this (Damodaran's B2 line).</summary>
    public decimal StrengthFailsBelowInterestCover { get; set; } = 1.5m;
}
