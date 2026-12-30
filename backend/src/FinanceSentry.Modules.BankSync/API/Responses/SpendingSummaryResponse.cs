namespace FinanceSentry.Modules.BankSync.API.Responses;

/// <summary>
/// The outflow, its top category and every category's amount, largest first, in <paramref name="Currency"/>;
/// <paramref name="NotSpendingIds"/> are the debits of the same scope the outflow leaves out.
/// </summary>
public record SpendingSummaryResponse(
    decimal Outflow,
    string Currency,
    string? TopCategory,
    IReadOnlyList<SpendingCategoryResponse> Categories,
    IReadOnlyList<Guid> NotSpendingIds);

public record SpendingCategoryResponse(string Category, decimal Amount);
