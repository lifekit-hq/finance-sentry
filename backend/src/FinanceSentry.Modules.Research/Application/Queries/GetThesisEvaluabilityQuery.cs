namespace FinanceSentry.Modules.Research.Application.Queries;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Repositories;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;

public record GetThesisEvaluabilityQuery(Guid UserId) : IQuery<IReadOnlyList<ThesisEvaluabilityReport>>;

/// <summary>
/// Per-trigger evaluability for every thesis a user owns, as the thesis monitor found it. A trigger
/// <see cref="Validation.ThesisTriggerVocabulary"/> would reject on save (one saved before that gate
/// existed) is reported with that reason. Every other trigger is evaluable only when the monitor's last
/// run produced a verdict for it: a well-formed trigger whose data is missing (no fundamentals, too few
/// periods, no price history) carries the monitor's reason, so the report never claims coverage the
/// monitor does not have. A trigger the monitor has not run since it was added or changed is
/// <see cref="ThesisEvaluabilityReasons.NotYetMonitored"/>.
/// </summary>
public record ThesisTriggerEvaluabilityView(
    string Metric,
    string Direction,
    decimal Threshold,
    bool IsEvaluable,
    string? Reason);

/// <summary>Narrative falsifiers are read by Ledger against the news on each review; no job evaluates them.</summary>
public static class NarrativeFalsifierStatus
{
    public const string ModelCheckedNotMonitored = "model-checked, not monitored";
}

public record NarrativeFalsifierView(string Text, string Status);

public static class ThesisEvaluabilityReasons
{
    public const string NotYetMonitored = "not_yet_monitored";
}

public record ThesisEvaluabilityReport(
    Guid ThesisId,
    string Ticker,
    int TriggerCount,
    int EvaluableCount,
    bool FullyCovered,
    IReadOnlyList<ThesisTriggerEvaluabilityView> Triggers,
    // Reported beside the triggers, never counted in them: TriggerCount, EvaluableCount and FullyCovered are unchanged.
    IReadOnlyList<NarrativeFalsifierView>? NarrativeFalsifiers = null,
    // When the monitor's run the report reads finished; null before the thesis was first monitored.
    DateTimeOffset? MonitoredAt = null);

public class GetThesisEvaluabilityQueryHandler(IThesisRepository repo)
    : IQueryHandler<GetThesisEvaluabilityQuery, IReadOnlyList<ThesisEvaluabilityReport>>
{
    public async Task<IReadOnlyList<ThesisEvaluabilityReport>> Handle(
        GetThesisEvaluabilityQuery query, CancellationToken ct)
    {
        var theses = await repo.ListAsync(query.UserId, ct);
        return theses.Select(ToReport).ToList();
    }

    private static ThesisEvaluabilityReport ToReport(InvestmentThesis thesis)
    {
        var snapshot = thesis.MonitorSnapshot;
        var views = thesis.InvalidationTriggers
            .Select(trigger =>
            {
                var (isEvaluable, reason) = Evaluability(thesis.Ticker, trigger, snapshot);
                return new ThesisTriggerEvaluabilityView(
                    trigger.Metric, trigger.Direction, trigger.Threshold, isEvaluable, reason);
            })
            .ToList();

        var evaluableCount = views.Count(v => v.IsEvaluable);

        return new ThesisEvaluabilityReport(
            thesis.Id,
            thesis.Ticker,
            views.Count,
            evaluableCount,
            FullyCovered: views.Count > 0 && evaluableCount == views.Count,
            views,
            thesis.NarrativeFalsifiers
                .Select(f => new NarrativeFalsifierView(f, NarrativeFalsifierStatus.ModelCheckedNotMonitored))
                .ToList(),
            snapshot?.At);
    }

    private static (bool IsEvaluable, string? Reason) Evaluability(
        string thesisTicker, ThesisInvalidationTrigger trigger, ThesisMonitorSnapshot? snapshot)
    {
        if (!ThesisTriggerEvaluability.IsStructurallyEvaluable(trigger, out var structural))
        {
            return (false, structural);
        }

        var key = ThesisMonitorSnapshot.TriggerKey(thesisTicker, trigger);
        if (snapshot is null)
        {
            return (false, ThesisEvaluabilityReasons.NotYetMonitored);
        }

        if (snapshot.EvaluableKeys.Contains(key, StringComparer.Ordinal))
        {
            return (true, null);
        }

        return snapshot.NonEvaluableReasons?.TryGetValue(key, out var reason) == true
            ? (false, reason)
            : (false, ThesisEvaluabilityReasons.NotYetMonitored);
    }
}
