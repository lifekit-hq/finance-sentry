namespace FinanceSentry.Modules.Wealth.Application.Queries;

using FinanceSentry.Core.Cqrs;

/// <summary>The observed income from the cashflow profile: its median complete month, in USD.</summary>
public record IncomeProfileResponse(
    decimal? ObservedMonthlyUsd,
    string? ObservedReason,
    string Currency = "USD",
    string Disclosure = IncomeProfileText.Disclosure);

public static class IncomeProfileText
{
    public const string Disclosure =
        "Context for your own planning, never a trading signal or advice. Observed income is what landed in the complete months.";
}

public record GetIncomeProfileQuery(Guid UserId) : IQuery<IncomeProfileResponse>;

public class GetIncomeProfileQueryHandler(IQueryHandler<GetCashflowProfileQuery, CashflowProfileResponse> cashflow)
    : IQueryHandler<GetIncomeProfileQuery, IncomeProfileResponse>
{
    public async Task<IncomeProfileResponse> Handle(GetIncomeProfileQuery query, CancellationToken cancellationToken)
    {
        var observed = await cashflow.Handle(new GetCashflowProfileQuery(query.UserId), cancellationToken);
        return new IncomeProfileResponse(observed.IncomeMonthlyMedian, observed.Reason);
    }
}
