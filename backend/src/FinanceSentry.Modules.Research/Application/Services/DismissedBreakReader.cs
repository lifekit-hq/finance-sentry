namespace FinanceSentry.Modules.Research.Application.Services;

using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Repositories;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;

/// <summary>
/// The thesis breaks the owner ruled invalid (#1612), read from the journal's
/// <see cref="ThesisEventType.BreakDismissed"/> events. A ruling names the break text the monitor stored, which is the
/// trigger and the evidence it breached on, so it covers a later breach only when that text is identical: new
/// observed values or periods read as new evidence and are raised again.
/// </summary>
public sealed class DismissedBreaks(IReadOnlyDictionary<Guid, HashSet<string>> byThesis)
{
    public static readonly DismissedBreaks None = new(new Dictionary<Guid, HashSet<string>>());

    public bool Covers(Guid thesisId, TriggerVerdict.Breached breach)
        => byThesis.TryGetValue(thesisId, out var texts) && texts.Contains(breach.Describe());
}

public static class DismissedBreakReader
{
    public static async Task<DismissedBreaks> ReadAsync(IThesisEventRepository events, Guid userId, CancellationToken ct)
    {
        var rulings = (await events.ListUnscopedAsync(userId, subjectId: null, ct))
            .Where(e => e is { EventType: ThesisEventType.BreakDismissed, DecisionNote: not null })
            .GroupBy(e => e.SubjectId)
            .ToDictionary(g => g.Key, g => g.Select(e => e.DecisionNote!).ToHashSet(StringComparer.Ordinal));
        return new DismissedBreaks(rulings);
    }
}
