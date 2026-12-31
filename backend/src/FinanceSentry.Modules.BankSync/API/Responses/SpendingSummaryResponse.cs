namespace FinanceSentry.Modules.BankSync.API.Responses;

/// <summary>
/// The outflow, its top category and every category's amount, largest first, in <paramref name="Currency"/>;
/// <paramref name="NotSpendingIds"/> are the debits of the same scope the outflow leaves out, and
/// <paramref name="Inflow"/> the money that came in over it, as the dashboard's income counts it.
/// </summary>
public record SpendingSummaryResponse(
    decimal Outflow,
    string Currency,
    string? TopCategory,
    IReadOnlyList<SpendingCategoryResponse> Categories,
    IReadOnlyList<Guid> NotSpendingIds,
    decimal Inflow);

public record SpendingCategoryResponse(string Category, decimal Amount);

/// <summary>
/// What one merchant took (<paramref name="Direction"/> <c>out</c>) or paid in (<c>in</c>) since
/// <paramref name="From"/>, in <paramref name="Currency"/>, over <paramref name="Count"/> transactions.
/// </summary>
public record MerchantSpendResponse(string Direction, decimal Amount, string Currency, int Count, DateOnly From);
