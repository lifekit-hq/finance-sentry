namespace FinanceSentry.Modules.Research.Application.Validation;

using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;
using Microsoft.Extensions.Logging;

/// <summary>
/// The data half of the trigger write gate (#1571), shared by every command that writes a thesis's
/// <see cref="InvestmentThesis.InvalidationTriggers"/> — a save, and a revert, which restores triggers exactly as a
/// save writes them. A trigger the write adds or changes that ALREADY breaches on current data is refused, because
/// the monitor's next run would break the thesis on a condition the owner never watched it cross. Structural
/// validation (<see cref="ThesisTriggerVocabulary"/>) runs first and needs no data; this runs before the write,
/// so a refused write changes nothing.
///
/// A trigger the stored thesis already carried is left alone — re-checking it would make a thesis whose
/// trigger is legitimately in breach impossible to edit. A data gap or a provider outage never blocks the
/// owner from writing down a thesis: a non-evaluable verdict holds the write open, and a failed fetch is
/// logged and skipped (the monitor reports the gap on its own run).
///
/// Only a trigger that can BREAK the thesis is refused. A price or relative-return breach opens a review
/// and never marks a thesis broken (<see cref="Commands.RunThesisMonitorCommandHandler"/>), so a position already
/// past its drawdown line stays recordable: the review on the next run is the signal the owner asked for,
/// not a false break.
/// </summary>
public static class ThesisTriggerBreachCheck
{
    /// <param name="stored">The thesis as stored, before the write.</param>
    /// <param name="ticker">The ticker the thesis will carry after the write.</param>
    /// <param name="next">The triggers the thesis will carry after the write.</param>
    /// <param name="entryPrice">The entry price the thesis will carry after the write.</param>
    public static async Task RefuseAlreadyBreachedAsync(
        LiveThesisTriggerEvaluator evaluator,
        ILogger logger,
        InvestmentThesis stored,
        string ticker,
        IReadOnlyList<ThesisInvalidationTrigger> next,
        decimal? entryPrice,
        CancellationToken ct)
    {
        var subjectChanged = !string.Equals(stored.Ticker, ticker, StringComparison.Ordinal);
        var carried = subjectChanged
            ? stored.InvalidationTriggers.Where(t => !string.IsNullOrEmpty(t.ProxyTicker)).ToList()
            : stored.InvalidationTriggers;
        var toCheck = ThesisTriggerBreachGuard
            .AddedOrChanged(carried, next)
            .Where(trigger => ThesisMetric.CanBreakThesis(trigger.Metric))
            .ToList();
        if (toCheck.Count == 0)
        {
            return;
        }

        var verdicts = new List<TriggerVerdict>(toCheck.Count);
        foreach (var trigger in toCheck)
        {
            try
            {
                verdicts.Add(await evaluator.EvaluateAsync(trigger, ticker, stored.CreatedAt, entryPrice, ct));
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(
                    ex, "Save-time breach check skipped for {Metric} on {Ticker} — the data could not be read",
                    trigger.Metric, LogValue.Escape(ticker));
            }
        }

        ThesisTriggerBreachGuard.EnsureNotAlreadyBreached(verdicts);
    }
}
