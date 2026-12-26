namespace FinanceSentry.Modules.Research.Application.Services;

/// <summary>
/// Defaults of the DCF (section <c>Valuation</c>, #1269). Every value is a fraction (0.05 = 5%) unless it says
/// otherwise; the client's overrides replace the matching assumption for one call and are echoed back.
/// </summary>
public sealed class ValuationOptions
{
    public const string SectionName = "Valuation";

    public const int MinProjectionYears = 3;
    public const int MaxProjectionYears = 10;

    /// <summary>Projection length (allowed range 3-10).</summary>
    public int ProjectionYears { get; set; } = 5;

    public decimal EquityRiskPremium { get; set; } = 0.05m;

    /// <summary>Terminal growth, capped at the lower of the risk-free rate and WACC less <see cref="TerminalGrowthWaccSpread"/>.</summary>
    public decimal TerminalGrowth { get; set; } = 0.025m;

    public decimal TerminalGrowthWaccSpread { get; set; } = 0.01m;

    /// <summary>A higher historical revenue CAGR is clamped to this for year 1 (flag <c>GROWTH_CAPPED</c>).</summary>
    public decimal Year1GrowthCap { get; set; } = 0.25m;

    /// <summary>
    /// Cash paid for businesses in one year of at least this share of the year before's revenue, with goodwill rising
    /// by at least a tenth of that cash, marks the revenue CAGR as including bought revenue (flag
    /// <c>GROWTH_INCLUDES_ACQUISITIONS</c>).
    /// </summary>
    public decimal AcquisitionCashShare { get; set; } = 0.15m;

    /// <summary>
    /// A share count and total assets that both rose by at least this share in one year, with cash raised from share
    /// issues under a tenth of the rise in assets, mark the revenue CAGR as including bought revenue: the new shares
    /// paid for a business (flag <c>GROWTH_INCLUDES_ACQUISITIONS</c>).
    /// </summary>
    public decimal AcquisitionShareRise { get; set; } = 0.20m;

    /// <summary>Tax rate when the effective rate is not derivable or below 0 (flag <c>TAX_RATE_DEFAULTED</c>).</summary>
    public decimal DefaultTaxRate { get; set; } = 0.21m;

    /// <summary>
    /// The highest ordinary corporate rate. An effective rate above this is measured again on pretax income before
    /// unusual items (flag <c>TAX_RATE_BEFORE_UNUSUAL_ITEMS</c>), and the after-tax cost of debt shields interest at
    /// no more than this rate (flag <c>DEBT_TAX_SHIELD_CAPPED</c>).
    /// </summary>
    public decimal HighTaxRate { get; set; } = 0.40m;

    /// <summary>
    /// An effective rate still above this, past the 78% petroleum rates of Norway and the United Kingdom, is cut to it
    /// (flag <c>TAX_RATE_CAPPED</c>), never replaced by <see cref="DefaultTaxRate"/>.
    /// </summary>
    public decimal MaxTaxRate { get; set; } = 0.80m;

    /// <summary>
    /// Spread over the risk-free rate used as the cost of debt when interest expense is missing. The risk-free rate
    /// plus this spread is also the lowest cost of equity the DCF uses (flag <c>COST_OF_EQUITY_FLOORED</c>).
    /// </summary>
    public decimal DefaultDebtSpread { get; set; } = 0.02m;

    /// <summary>
    /// The highest pre-tax cost of debt (interest expense over total debt) the DCF uses is the risk-free rate plus this.
    /// A higher one is cut to that ceiling when the filer paid at least <see cref="MinInterestPaidShare"/> of its
    /// interest line in cash that year (flag <c>COST_OF_DEBT_CAPPED</c>); otherwise the default cost of debt replaces
    /// it (flag <c>COST_OF_DEBT_DEFAULTED</c>).
    /// </summary>
    public decimal MaxDebtSpread { get; set; } = 0.10m;

    /// <summary>
    /// The share of an interest line above the <see cref="MaxDebtSpread"/> ceiling that the filer must have paid in cash
    /// the same year for the line to count as a real borrowing rate rather than finance charges that are not interest.
    /// </summary>
    public decimal MinInterestPaidShare { get; set; } = 0.5m;

    /// <summary>
    /// Depreciation above capital expenditure (3-year averages, shares of revenue) that makes up at least this share of
    /// the free cash flow before working capital flags <c>DEPRECIATION_ABOVE_CAPEX</c>.
    /// </summary>
    public decimal DepreciationAboveCapexShare { get; set; } = 0.25m;

    /// <summary>Terminal value above this share of enterprise value flags <c>TERMINAL_HEAVY</c>.</summary>
    public decimal TerminalHeavyShare { get; set; } = 0.75m;

    /// <summary>The base year is the trailing twelve months when the newest quarter ends this many days after the latest annual period.</summary>
    public int TtmMinGapDays { get; set; } = 120;

    /// <summary>
    /// A trailing-twelve-month base revenue further than this share above or below the latest annual revenue flags
    /// <c>BASE_YEAR_FAR_FROM_ANNUAL</c>.
    /// </summary>
    public decimal BaseYearFarFromAnnualShare { get; set; } = 0.20m;

    /// <summary>
    /// Equity-accounted investments at book value of at least this share of the equity value the DCF computes flag
    /// <c>EQUITY_INVESTMENTS_OMITTED</c>: the value leaves them and their income out.
    /// </summary>
    public decimal EquityInvestmentsMaterialShare { get; set; } = 0.10m;
}
