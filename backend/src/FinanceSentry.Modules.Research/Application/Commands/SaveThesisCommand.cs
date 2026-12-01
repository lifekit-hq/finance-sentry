namespace FinanceSentry.Modules.Research.Application.Commands;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Application.Validation;
using FinanceSentry.Modules.Research.Domain.Exceptions;
using FinanceSentry.Modules.Research.Domain.Repositories;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;
using Microsoft.Extensions.Logging;

public record SaveThesisCommand(
    Guid UserId,
    Guid? Id,
    string Ticker,
    string ThesisText,
    IReadOnlyList<ThesisDataPoint> KeyDataPoints,
    IReadOnlyList<ThesisCatalyst> Catalysts,
    IReadOnlyList<ThesisInvalidationTrigger> InvalidationTriggers,
    decimal? EntryPrice = null,
    string? DecisionNote = null,
    ThesisEventOrigin Origin = ThesisEventOrigin.User,
    string? Rationale = null,
    ThesisEvidenceRefs? Evidence = null,
    // Null leaves the stored falsifiers as they are (a caller that does not know the field must not wipe them);
    // an empty list clears them; on create null means none.
    IReadOnlyList<string>? NarrativeFalsifiers = null) : ICommand<ThesisDto>;

public class SaveThesisCommandHandler(
    IThesisRepository repo,
    IThesisEventRecorder eventRecorder,
    IResearchWriteScope writeScope,
    ThesisOriginReader originReader,
    LiveThesisTriggerEvaluator triggerEvaluator,
    ILogger<SaveThesisCommandHandler> logger)
    : ICommandHandler<SaveThesisCommand, ThesisDto>
{
    public async Task<ThesisDto> Handle(SaveThesisCommand cmd, CancellationToken ct)
    {
        ThesisTriggerVocabulary.Validate(cmd.InvalidationTriggers);
        var narrativeFalsifiers = cmd.NarrativeFalsifiers is null
            ? null
            : NarrativeFalsifierRules.Normalize(cmd.NarrativeFalsifiers);

        InvestmentThesis thesis;
        var isNewThesis = cmd.Id is null;
        ThesisVersion? prior = null;

        if (cmd.Id is { } id)
        {
            var existing = await repo.FindAsync(cmd.UserId, id, ct)
                ?? throw new ThesisNotFoundException();
            thesis = existing;
            prior = ThesisVersion.Of(existing);
        }
        else
        {
            thesis = new InvestmentThesis { UserId = cmd.UserId };
        }

        await RefuseTriggersAlreadyBreachedAsync(cmd, thesis, ct);

        thesis.Ticker = cmd.Ticker.Trim().ToUpperInvariant();
        thesis.ThesisText = cmd.ThesisText.Trim();
        thesis.EntryPrice = cmd.EntryPrice;
        thesis.KeyDataPoints = cmd.KeyDataPoints.ToList();
        thesis.Catalysts = cmd.Catalysts.ToList();
        thesis.InvalidationTriggers = cmd.InvalidationTriggers.ToList();
        if (narrativeFalsifiers is not null)
        {
            thesis.NarrativeFalsifiers = narrativeFalsifiers.ToList();
        }

        var current = ThesisVersion.Of(thesis);
        var revised = prior is not null && !prior.SameContentAs(current);

        var audit = new ThesisAudit(prior, current, Trimmed(cmd.Rationale) ?? Trimmed(cmd.DecisionNote), cmd.Evidence);
        await writeScope.RunAsync(cmd.Origin, async () =>
        {
            await repo.UpsertAsync(thesis, ct);
            if (isNewThesis)
            {
                await RecordAsync(thesis, cmd, ThesisEventType.Created, audit, cmd.DecisionNote, ct);
            }
            else if (revised)
            {
                await RecordAsync(thesis, cmd, ThesisEventType.Revised, audit, audit.Rationale, ct);
            }

            return thesis;
        }, ct);

        var origin = isNewThesis || revised
            ? cmd.Origin
            : ThesisOriginReader.Resolve(await originReader.ForThesesAsync(cmd.UserId, [thesis.Id], ct), thesis.Id);

        return new ThesisDto(
            thesis.Id, thesis.Ticker, thesis.ThesisText,
            thesis.KeyDataPoints, thesis.Catalysts, thesis.InvalidationTriggers,
            thesis.CreatedAt, thesis.UpdatedAt, thesis.BrokenAt, thesis.BrokenReason, thesis.EntryPrice,
            origin.ToString(), thesis.NarrativeFalsifiers.ToList());
    }

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// The data half of the save-time trigger gate (#1571): a trigger this save adds or changes that ALREADY
    /// breaches on current data is refused, because the monitor's next run would break the thesis on a
    /// condition the owner never watched it cross. Structural validation
    /// (<see cref="ThesisTriggerVocabulary"/>) runs first and needs no data; this runs before the write, so a
    /// refused save changes nothing.
    ///
    /// A trigger the stored thesis already carried is left alone — re-checking it would make a thesis whose
    /// trigger is legitimately in breach impossible to edit. A data gap or a provider outage never blocks the
    /// owner from writing down a thesis: a non-evaluable verdict holds the save open, and a failed fetch is
    /// logged and skipped (the monitor reports the gap on its own run).
    ///
    /// Only a trigger that can BREAK the thesis is refused. A price or relative-return breach opens a review
    /// and never marks a thesis broken (<see cref="RunThesisMonitorCommandHandler"/>), so a position already
    /// past its drawdown line stays recordable: the review on the next run is the signal the owner asked for,
    /// not a false break.
    /// </summary>
    private async Task RefuseTriggersAlreadyBreachedAsync(
        SaveThesisCommand cmd, InvestmentThesis thesis, CancellationToken ct)
    {
        var ticker = cmd.Ticker.Trim().ToUpperInvariant();
        var subjectChanged = !string.Equals(thesis.Ticker, ticker, StringComparison.Ordinal);
        var stored = subjectChanged
            ? thesis.InvalidationTriggers.Where(t => !string.IsNullOrEmpty(t.ProxyTicker)).ToList()
            : thesis.InvalidationTriggers;
        var toCheck = ThesisTriggerBreachGuard
            .AddedOrChanged(stored, cmd.InvalidationTriggers)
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
                verdicts.Add(await triggerEvaluator.EvaluateAsync(
                    trigger, ticker, thesis.CreatedAt, cmd.EntryPrice, ct));
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(
                    ex, "Save-time breach check skipped for {Metric} on {Ticker} — the data could not be read",
                    trigger.Metric, ticker);
            }
        }

        ThesisTriggerBreachGuard.EnsureNotAlreadyBreached(verdicts);
    }

    /// <summary>
    /// FR-001/FR-002: one Created event per thesis, never on update; a Revised event for a content change. When Ledger
    /// made the change the append is part of the write's transaction and a failure rolls the thesis back, so the caller
    /// retries a clean write (the audit trail is what makes a Ledger change visible and reversible). The owner's own
    /// save keeps the journal best-effort: the append runs after the thesis is committed, and failing the call then
    /// would make the caller retry and write another row, since a create carries a fresh id (issue #626). Logged at
    /// error, because a lost event has no backfill path (unlike a missing quote, which
    /// <see cref="ThesisEventRecorder"/> marks PricesPending for the weekly job).
    /// </summary>
    private async Task RecordAsync(
        InvestmentThesis thesis, SaveThesisCommand cmd, ThesisEventType eventType, ThesisAudit audit, string? decisionNote,
        CancellationToken ct)
    {
        try
        {
            await eventRecorder.RecordAuditedAsync(
                thesis.UserId, ThesisSubjectType.Thesis, thesis.Id, thesis.Ticker,
                eventType, cmd.Origin, audit, decisionNote, ct);
        }
        catch (Exception ex) when (cmd.Origin == ThesisEventOrigin.User)
        {
            logger.LogError(
                ex, "{EventType}-event recording failed for thesis {ThesisId} ({Ticker}) — thesis saved without it",
                eventType, thesis.Id, thesis.Ticker);
        }
    }
}
