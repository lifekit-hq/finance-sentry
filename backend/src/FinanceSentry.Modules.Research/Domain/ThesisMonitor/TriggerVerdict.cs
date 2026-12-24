namespace FinanceSentry.Modules.Research.Domain.ThesisMonitor;

using System.Globalization;

/// <summary>
/// Outcome of evaluating a single <see cref="ThesisInvalidationTrigger"/> against fundamentals
/// and/or price history. Modeled as a closed abstract record hierarchy so consumers can pattern-match
/// exhaustively without a separate discriminator field.
/// </summary>
public abstract record TriggerVerdict
{
    public sealed record Breached(
        string Metric,
        decimal[] ObservedValues,
        string[] Periods,
        decimal Threshold,
        string Direction) : TriggerVerdict
    {
        private const string NumberFormat = "0.####";

        /// <summary>What the data showed, and over which periods — the evidence half of a breach.</summary>
        public string DescribeObservation()
            => $"observed [{string.Join(", ", ObservedValues.Select(Number))}] over [{string.Join(", ", Periods)}]";

        /// <summary>
        /// The breach as one sentence: what the trigger asked, and what the data showed. The monitor stores it
        /// as <see cref="Domain.InvestmentThesis.BrokenReason"/> and the save-time guard (#1571) names the
        /// refused trigger with it, so both read identically.
        /// </summary>
        public string Describe() => $"{Metric} {Direction} {Number(Threshold)} — {DescribeObservation()}";

        // Invariant throughout: the text is read back by the unbreak check and asserted by tests, so a
        // comma-decimal locale must not change it.
        private static string Number(decimal value) => value.ToString(NumberFormat, CultureInfo.InvariantCulture);
    }

    public sealed record Held : TriggerVerdict;

    public sealed record NonEvaluable(string Reason) : TriggerVerdict;
}

/// <summary>
/// Closed set of reasons a trigger could not be evaluated (never a breach).
/// </summary>
public static class NonEvaluableReason
{
    public const string NoFundamentals = "no_fundamentals";

    /// <summary>
    /// The trigger's period basis carries the subject's statements, but not the line its metric reads: the source
    /// serving that basis does not report it (Yahoo's quarters carry no diluted EPS). Never
    /// <see cref="NoFundamentals"/>, which says the basis has no facts at all.
    /// </summary>
    public const string ConceptNotReported = "concept_not_reported";

    public const string InsufficientPeriods = "insufficient_periods";
    public const string DivideByZero = "divide_by_zero";

    /// <summary>A growth trigger whose prior-year value is zero or negative: no growth rate exists off that base.</summary>
    public const string NonPositiveBase = "non_positive_base";
    public const string NoPriceHistory = "no_price_history";
    public const string UnsupportedMetric = "unsupported_metric";
    public const string InvalidDirection = "invalid_direction";
    public const string InvalidConsecutivePeriods = "invalid_consecutive_periods";
    public const string MissingBenchmarkConfiguration = "missing_benchmark_configuration";
    public const string NoBenchmarkHistory = "no_benchmark_history";
    public const string CurrencyMismatchPrefix = "currency_mismatch:";

    public static string CurrencyMismatch(string currency) => CurrencyMismatchPrefix + currency;
}
