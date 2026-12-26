namespace FinanceSentry.Modules.Research.Application.Services;

/// <summary>
/// The statement history a DCF is built from (#1269), from one provider and one basis so that no ratio divides
/// one provider's figure by another's. Annual periods only, newest first; the cash-flow lines keep the provider's
/// sign convention (capex and a working-capital outflow negative), which the DCF query normalizes.
/// </summary>
public interface IDcfInputsSource
{
    /// <summary>The ticker's statement history, or <c>null</c> when the provider has none or could not be read.</summary>
    Task<DcfInputs?> GetAsync(string ticker, CancellationToken ct = default);
}

/// <summary>
/// <see cref="Annual"/> is newest first. <see cref="TtmRevenue"/> is the sum of the four newest consecutive
/// quarters (null unless all four are present) and <see cref="LatestQuarterEnd"/> the end of the newest one: the
/// base year when the latest annual period is stale. <see cref="Currency"/> is the one currency every figure is
/// stated in, which need not be the reporting currency of the quote's debt and cash (PBR's statements are in
/// dollars, its quoteSummary debt and cash in reais); null when a figure names none or two figures name different
/// ones. Every figure is nullable: a missing line is null, never zero.
/// </summary>
public sealed record DcfInputs(
    IReadOnlyList<DcfAnnualPeriod> Annual,
    decimal? TtmRevenue,
    DateOnly? LatestQuarterEnd,
    string? Currency);

/// <summary>
/// One fiscal year's lines, in <see cref="DcfInputs.Currency"/>. Interest expense and tax provision are positive when paid.
/// <see cref="UnusualItems"/> is the provider's total of the one-off items inside pretax income: write-offs,
/// impairments and restructuring negative, one-off gains positive.
/// <see cref="DepreciationAndAmortization"/> is the whole non-cash charge for long-lived assets, depletion included.
/// <see cref="EquityInvestments"/> is the year-end book value of equity-accounted investments (joint ventures and
/// associates), whose income sits below operating income.
/// The acquisition lines tell whether the revenue growth was bought: <see cref="SharesOutstanding"/> is the year-end
/// count of ordinary shares, <see cref="BusinessPurchases"/> the cash paid for businesses net of the cash they held
/// (a cash-flow line, negative when paid), <see cref="Goodwill"/> and <see cref="TotalAssets"/> year-end balances, and
/// <see cref="ShareIssuance"/> the cash raised by issuing shares (positive when raised).
/// <see cref="InterestPaid"/> is the interest paid in cash in the year, positive when paid, whichever part of the
/// cash-flow statement the filer reports it in.
/// </summary>
public sealed record DcfAnnualPeriod(
    DateOnly PeriodEnd,
    decimal? Revenue,
    decimal? OperatingIncome,
    decimal? TaxProvision,
    decimal? PretaxIncome,
    decimal? UnusualItems,
    decimal? InterestExpense,
    decimal? DepreciationAndAmortization,
    decimal? CapitalExpenditure,
    decimal? ChangeInWorkingCapital,
    decimal? EquityInvestments = null,
    decimal? SharesOutstanding = null,
    decimal? BusinessPurchases = null,
    decimal? Goodwill = null,
    decimal? TotalAssets = null,
    decimal? ShareIssuance = null,
    decimal? InterestPaid = null);
