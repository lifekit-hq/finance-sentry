namespace FinanceSentry.Modules.Research.Application.Validation;

using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Exceptions;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;

/// <summary>
/// Save-time data guard (#1571): a trigger that is ALREADY breaching when it is saved would break the
/// thesis on the monitor's very next run, on a condition the owner never watched it cross (a revenue
/// trigger saved at -5%). The save path evaluates the triggers this save adds or changes against current
/// data and refuses on a breach; <see cref="ThesisTriggerVocabulary"/> stays the structural half of the
/// same gate, which needs no data at all.
///
/// Pure and deterministic: the caller fetches the data and evaluates (<see cref="ThesisBreakEvaluator"/>),
/// this decides. Only a breach refuses — a trigger the data cannot evaluate holds the save open, and a
/// caller whose data source is down must save rather than block the owner on an outage.
/// </summary>
public static class ThesisTriggerBreachGuard
{
    /// <summary>
    /// The triggers <paramref name="next"/> adds or changes relative to <paramref name="previous"/> — the
    /// only ones a current-data breach may refuse. A stored trigger that is legitimately in breach must not
    /// make the thesis uneditable, so an unchanged trigger is never re-checked.
    /// </summary>
    public static IReadOnlyList<ThesisInvalidationTrigger> AddedOrChanged(
        IReadOnlyList<ThesisInvalidationTrigger> previous,
        IReadOnlyList<ThesisInvalidationTrigger> next)
    {
        // A trigger is "the same" when every field a monitor run reads is the same, which is record equality;
        // matching as a multiset (each stored trigger accounts for at most one of the saved ones) makes
        // reordering a no-change and still reports a genuine duplicate as added.
        var unmatched = previous.ToList();
        return next.Where(trigger => !unmatched.Remove(trigger)).ToList();
    }

    /// <summary>
    /// Refuses the save with <see cref="Domain.Exceptions.ThesisTriggerAlreadyBreachedException"/> on the
    /// first verdict that breaches; silent otherwise.
    /// </summary>
    public static void EnsureNotAlreadyBreached(IReadOnlyList<TriggerVerdict> verdicts)
    {
        if (verdicts.OfType<TriggerVerdict.Breached>().FirstOrDefault() is { } breach)
        {
            throw new ThesisTriggerAlreadyBreachedException(breach.Metric, breach.DescribeObservation());
        }
    }
}
