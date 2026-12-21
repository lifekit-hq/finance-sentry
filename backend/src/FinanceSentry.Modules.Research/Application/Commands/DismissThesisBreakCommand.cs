namespace FinanceSentry.Modules.Research.Application.Commands;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Exceptions;
using FinanceSentry.Modules.Research.Domain.Repositories;

/// <summary>
/// Records the owner's ruling that a thesis's current break is invalid (#1612) and clears it. The ruling is a
/// <see cref="ThesisEventType.BreakDismissed"/> event holding the break text (the trigger and the evidence the monitor
/// breached on); the monitor keeps that break closed on every later run and raises the trigger again only when its
/// evidence differs. The owner's call alone: only a confirmed <see cref="Domain.Revisions.ThesisRevisionKind.DismissBreak"/>
/// proposal sends it.
/// </summary>
public sealed record DismissThesisBreakCommand(Guid UserId, Guid ThesisId, string Reason) : ICommand<DismissThesisBreakResult>;

public sealed record DismissThesisBreakResult(Guid ThesisId, string Ticker, string DismissedBreak);

public sealed class DismissThesisBreakCommandHandler(
    IThesisRepository theses,
    IThesisEventRecorder eventRecorder,
    IAlertGeneratorService alertGenerator)
    : ICommandHandler<DismissThesisBreakCommand, DismissThesisBreakResult>
{
    public async Task<DismissThesisBreakResult> Handle(DismissThesisBreakCommand cmd, CancellationToken ct)
    {
        var reason = cmd.Reason?.Trim();
        if (string.IsNullOrEmpty(reason))
        {
            throw new InvalidThesisReviewException("a reason is required - it is the owner's ruling on the break.");
        }

        var thesis = await theses.FindAsync(cmd.UserId, cmd.ThesisId, ct) ?? throw new ThesisNotFoundException();
        if (thesis.BrokenAt is null || string.IsNullOrWhiteSpace(thesis.BrokenReason))
        {
            throw new ThesisNotBrokenException();
        }

        var breakText = thesis.BrokenReason;

        // The ruling is written first and is not best-effort: if clearing the thesis fails after it, the next monitor
        // run reads the ruling, sees no breach and clears the thesis itself.
        await eventRecorder.RecordAuditedAsync(
            cmd.UserId, ThesisSubjectType.Thesis, thesis.Id, thesis.Ticker,
            ThesisEventType.BreakDismissed, ThesisEventOrigin.User,
            new ThesisAudit(Prior: null, New: null, reason, Evidence: null),
            breakText, ct);

        thesis.BrokenAt = null;
        thesis.BrokenReason = null;
        await theses.UpsertAsync(thesis, ct);
        await alertGenerator.ResolveThesisBreakAlertAsync(thesis.UserId, thesis.Id, ct);

        return new DismissThesisBreakResult(thesis.Id, thesis.Ticker, breakText);
    }
}
