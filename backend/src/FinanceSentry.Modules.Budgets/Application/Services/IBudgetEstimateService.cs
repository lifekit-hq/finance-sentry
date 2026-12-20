namespace FinanceSentry.Modules.Budgets.Application.Services;

using FinanceSentry.Modules.Budgets.API.Responses;

public interface IBudgetEstimateService
{
    /// <summary>
    /// The estimate of <paramref name="year"/>-<paramref name="month"/> for the user.
    /// </summary>
    /// <param name="asOf">The moment the month is read at: a month in progress is paced to it.</param>
    Task<BudgetSummaryResponse> ComputeAsync(
        Guid userId,
        int year,
        int month,
        DateTime asOf,
        CancellationToken ct = default);
}
