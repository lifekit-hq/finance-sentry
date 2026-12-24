namespace FinanceSentry.Modules.Research.Domain.ThesisMonitor;

/// <summary>
/// What the thesis monitor could evaluate on its last run for one thesis (#1375): the trigger keys
/// that produced a verdict, why each of the others could not, and how many triggers the thesis had.
/// The next run diffs against it, so a trigger that evaluated last run and fails now is a coverage
/// regression the owner is told about, not a quiet slide into <c>PARTIALLY_MONITORABLE</c>; and
/// <c>get_thesis_evaluability</c> reports from it, so its coverage is the monitor's. Stored on the
/// thesis row; the evaluable count is <see cref="EvaluableKeys"/>.Count.
/// </summary>
/// <param name="NonEvaluableReasons">
/// Trigger key to the run's <see cref="NonEvaluableReason"/>; null on a snapshot stored before the
/// reasons were kept.
/// </param>
public sealed record ThesisMonitorSnapshot(
    DateTimeOffset At,
    int TotalTriggers,
    IReadOnlyList<string> EvaluableKeys,
    IReadOnlyDictionary<string, string>? NonEvaluableReasons = null)
{
    /// <summary>
    /// A trigger's identity across runs: what it reads and how, not its threshold, so editing a threshold
    /// never reads as a coverage change.
    /// </summary>
    public static string TriggerKey(string thesisTicker, ThesisInvalidationTrigger trigger)
        => string.Join(
            '|',
            trigger.Metric,
            trigger.ProxyTicker ?? thesisTicker,
            trigger.PeriodType,
            trigger.Direction,
            trigger.ConsecutivePeriods,
            trigger.BenchmarkTicker,
            trigger.WindowDays);
}
