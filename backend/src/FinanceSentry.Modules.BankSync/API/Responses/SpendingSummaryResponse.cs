namespace FinanceSentry.Modules.BankSync.API.Responses;

/// <summary>The outflow, its top category and every category's amount, largest first, in <paramref name="Currency"/>.</summary>
public record SpendingSummaryResponse(
    decimal Outflow,
    string Currency,
    string? TopCategory,
    IReadOnlyList<SpendingCategoryResponse> Categories);

public record SpendingCategoryResponse(string Category, decimal Amount);
