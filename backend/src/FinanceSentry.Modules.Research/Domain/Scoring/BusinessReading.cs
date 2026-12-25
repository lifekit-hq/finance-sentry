namespace FinanceSentry.Modules.Research.Domain.Scoring;

/// <summary>The ids of the five Business checks (verdict rules v3). Stable strings: they are stored and shown.</summary>
public static class BusinessCheckIds
{
    public const string Profit = "profit";
    public const string Return = "return";
    public const string Growth = "growth";
    public const string Strength = "strength";
    public const string Dilution = "dilution";

    public static readonly IReadOnlyList<string> All = [Profit, Return, Growth, Strength, Dilution];
}

/// <summary>How one Business check stands: scored, left out because it does not fit this kind of company, or unread for want of figures.</summary>
public enum BusinessCheckState
{
    Scored,
    LeftOut,
    Unread,
}

/// <summary>
/// One Business check: a 0 to 100 score with the figures it read (invariant-culture strings so a reader can show and
/// re-check them). <see cref="Score"/> is null unless <see cref="State"/> is <see cref="BusinessCheckState.Scored"/>:
/// a check that is left out or unread is never a zero. <see cref="Failed"/> is set only on Strength, when a leverage bar
/// is breached.
/// </summary>
public sealed record BusinessCheck(
    string Id,
    BusinessCheckState State,
    int? Score,
    string Detail,
    IReadOnlyDictionary<string, string?> Inputs,
    bool Failed = false);

/// <summary>
/// The Business reading: the average of the scored checks, or null (<see cref="UnreadReason"/>) when fewer than
/// <c>MinChecks</c> could be scored. <see cref="CapReason"/> is set when the score was held below the BUY bar by a failed
/// Strength check or by cash burn with no profit.
/// </summary>
public sealed record BusinessReading(
    int? Score,
    IReadOnlyList<BusinessCheck> Checks,
    int YearsRead,
    string? CapReason,
    string? UnreadReason)
{
    public static BusinessReading Unread(string reason) => new(null, [], 0, null, reason);
}

/// <summary>
/// One fiscal year's figures behind the Business checks, in the filer's reporting unit; every figure is null when the filing
/// does not carry it (never zero). <see cref="Capex"/> is positive spend. <see cref="NetDebt"/> is borrowings less cash.
/// <see cref="Ebitda"/> is operating income plus depreciation and amortization.
/// </summary>
public sealed record BusinessYear(
    DateOnly PeriodEnd,
    decimal? Revenue,
    decimal? OperatingIncome,
    decimal? OperatingCashFlow,
    decimal? Capex,
    decimal? Roic,
    decimal? Roe,
    decimal? NetDebt,
    decimal? Ebitda,
    decimal? InterestExpense,
    decimal? DilutedShares);

/// <summary>
/// What the Business checks read: up to three fiscal years newest first, whether the company is a bank, broker or insurer,
/// and today's growth and gross-margin readings from the quarterly fundamentals scorer.
/// </summary>
public sealed record BusinessInputs(
    IReadOnlyList<BusinessYear> Years,
    bool IsFinancial,
    decimal? RevenueYoy,
    decimal? EpsYoy,
    decimal? GrossMarginLatest,
    decimal? GrossMarginTrend);
