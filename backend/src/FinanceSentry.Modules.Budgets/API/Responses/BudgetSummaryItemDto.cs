namespace FinanceSentry.Modules.Budgets.API.Responses;

/// <summary>One line of a month's estimate, USD.</summary>
/// <param name="Estimate">The line's estimated amount; null when the history cannot suggest one.</param>
/// <param name="Source"><c>history</c>, <c>commitment</c> or <c>none</c> (spend with no estimate yet).</param>
/// <param name="ExpectedMonthEnd">Where the line is expected to finish the month; what was spent for a past month.</param>
public record BudgetSummaryItemDto(
    string Category,
    string CategoryLabel,
    decimal? Estimate,
    string Source,
    decimal Spent,
    decimal Remaining,
    bool IsOverBudget,
    string Currency,
    decimal PaceRatio,
    decimal ProjectedMonthEndSpend,
    bool IsOffPace,
    decimal ExpectedMonthEnd);
