namespace FinanceSentry.Modules.Research.Application.Commands;

using FinanceSentry.Core.Auditing;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Exceptions;
using FinanceSentry.Modules.Research.Domain.Repositories;
using FinanceSentry.Modules.Research.Domain.Revisions;

public enum ThesisRevisionVerdict
{
    Confirm,
    Reject,
}

public enum ThesisRevisionOutcome
{
    Confirmed,
    Rejected,

    /// <summary>A promotion the 022 risk gate refused: nothing was written and the proposal is still pending.</summary>
    RiskGateRefused,
}

/// <summary>
/// The owner's verdict on a pending proposal. Confirm is the single step that writes: a promotion goes through
/// <see cref="PromoteCandidateCommand"/> (so the risk gate runs first and an override is the owner's alone), a narrative or
/// trigger change through <see cref="SaveThesisCommand"/>, a close through <see cref="DeleteThesisCommand"/>, each stamped as
/// the owner's own write with the proposal's rationale and evidence in the audit. Reject needs the real reason, kept as
/// the counterfactual. A decision claims the proposal first with one conditional Pending-to-decided write, so two
/// overlapping decisions cannot both act; a confirm that writes nothing (risk gate refusal, a failure) releases the claim.
/// A proposal past its expiry is expired instead, by a write that is also conditional on Pending, so it never overwrites a
/// decision that landed after the read. Only the owner's own session decides: the handler refuses every other actor (a service token,
/// the in-app agent, a job), so the boundary does not rest on a transport attribute alone.
/// </summary>
public sealed record DecideThesisRevisionCommand(
    Guid UserId,
    Guid RevisionId,
    ThesisRevisionVerdict Verdict,
    string? Note,
    bool OverrideRisk = false) : ICommand<DecideThesisRevisionResult>;

public sealed record DecideThesisRevisionResult(
    ThesisRevisionOutcome Outcome,
    ThesisRevisionDto Revision,
    ThesisDto? Thesis = null,
    RiskGateVerdict? Gate = null,
    string? Note = null);

public sealed class DecideThesisRevisionCommandHandler(
    IThesisRevisionRepository revisions,
    IThesisRepository theses,
    ICommandHandler<PromoteCandidateCommand, PromoteCandidateResult> promote,
    ICommandHandler<SaveThesisCommand, ThesisDto> saveThesis,
    ICommandHandler<DeleteThesisCommand, bool> deleteThesis,
    ICommandHandler<DismissThesisBreakCommand, DismissThesisBreakResult> dismissBreak,
    IThesisEventRecorder recorder,
    IAuditActor actor)
    : ICommandHandler<DecideThesisRevisionCommand, DecideThesisRevisionResult>
{
    private static readonly AuditActorKind[] OwnerActors = [AuditActorKind.OwnerSession, AuditActorKind.McpPersonal];

    public async Task<DecideThesisRevisionResult> Handle(DecideThesisRevisionCommand command, CancellationToken ct)
    {
        if (!OwnerActors.Contains(actor.Kind))
        {
            throw new ThesisRevisionOwnerOnlyException();
        }

        var note = string.IsNullOrWhiteSpace(command.Note) ? null : command.Note.Trim();
        if (note is { Length: > ThesisRevision.MaxDecisionNoteLength })
        {
            throw new InvalidThesisRevisionException($"the note is at most {ThesisRevision.MaxDecisionNoteLength} characters.");
        }

        if (command.Verdict == ThesisRevisionVerdict.Reject && note is null)
        {
            throw new InvalidThesisRevisionException("say why you are rejecting it - the reason is kept as the counterfactual.");
        }

        var revision = await revisions.GetAsync(command.UserId, command.RevisionId, ct)
            ?? throw new ThesisRevisionNotFoundException();
        if (revision.Status != ThesisRevisionStatus.Pending)
        {
            throw new ThesisRevisionNotPendingException(revision.Status.ToString());
        }

        if (revision.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            if (!await revisions.TryExpireUnscopedAsync(command.UserId, revision.Id, ct))
            {
                throw new ThesisRevisionNotPendingException("decided");
            }

            throw new ThesisRevisionNotPendingException(nameof(ThesisRevisionStatus.Expired));
        }

        var verdict = command.Verdict == ThesisRevisionVerdict.Reject ? ThesisRevisionStatus.Rejected : ThesisRevisionStatus.Confirmed;
        var decidedAt = DateTimeOffset.UtcNow;
        if (!await revisions.TryClaimAsync(command.UserId, revision.Id, verdict, note, decidedAt, ct))
        {
            throw new ThesisRevisionNotPendingException("decided");
        }

        revision.Status = verdict;
        revision.DecidedAt = decidedAt;
        revision.DecisionNote = note;
        if (verdict == ThesisRevisionStatus.Rejected)
        {
            return new DecideThesisRevisionResult(ThesisRevisionOutcome.Rejected, ThesisRevisionDto.From(revision));
        }

        try
        {
            var result = revision.Kind switch
            {
                ThesisRevisionKind.Promote => await ConfirmPromoteAsync(command, revision, ct),
                ThesisRevisionKind.Close => await ConfirmCloseAsync(command, revision, ct),
                ThesisRevisionKind.DismissBreak => await ConfirmDismissBreakAsync(command, revision, ct),
                _ => await ConfirmReviseAsync(command, revision, ct),
            };
            if (result.Outcome == ThesisRevisionOutcome.Confirmed)
            {
                return result;
            }

            await ReleaseClaimAsync(revision);
            return result with { Revision = ThesisRevisionDto.From(revision) };
        }
        catch when (revision.ResultThesisId is null)
        {
            await ReleaseClaimAsync(revision);
            throw;
        }
    }

    private async Task<DecideThesisRevisionResult> ConfirmPromoteAsync(
        DecideThesisRevisionCommand command, ThesisRevision revision, CancellationToken ct)
    {
        var result = await promote.Handle(
            new PromoteCandidateCommand(
                command.UserId,
                revision.SubjectId,
                Triggers: null,
                command.OverrideRisk,
                revision.ProposedUsd,
                DecisionNote: revision.Rationale,
                revision.Paper,
                ThesisEventOrigin.User,
                revision.Evidence,
                revision.Proposed),
            ct);

        if (result.ThesisId is not { } thesisId)
        {
            if (result.Gate.Decision == RiskGateDecision.Refused)
            {
                return new DecideThesisRevisionResult(
                    ThesisRevisionOutcome.RiskGateRefused, ThesisRevisionDto.From(revision), Gate: result.Gate, Note: result.Note);
            }

            throw new InvalidThesisRevisionException("the candidate is no longer active; reject this proposal.");
        }

        await Finish(revision, thesisId, ct);
        var thesis = await theses.FindAsync(command.UserId, thesisId, ct);
        return new DecideThesisRevisionResult(
            ThesisRevisionOutcome.Confirmed, ThesisRevisionDto.From(revision), thesis is null ? null : ToDto(thesis),
            result.Gate);
    }

    private async Task<DecideThesisRevisionResult> ConfirmReviseAsync(
        DecideThesisRevisionCommand command, ThesisRevision revision, CancellationToken ct)
    {
        var thesis = await theses.FindAsync(command.UserId, revision.SubjectId, ct)
            ?? throw new InvalidThesisRevisionException("the thesis no longer exists; reject this proposal.");
        var merged = ThesisRevisionMerge.Apply(ThesisVersion.Of(thesis), revision.Proposed);

        var saved = await saveThesis.Handle(
            new SaveThesisCommand(
                command.UserId,
                thesis.Id,
                merged.Ticker,
                merged.ThesisText,
                merged.KeyDataPoints,
                merged.Catalysts,
                merged.InvalidationTriggers,
                merged.EntryPrice,
                DecisionNote: null,
                ThesisEventOrigin.User,
                Rationale: ConfirmedRationale(revision),
                Evidence: revision.Evidence,
                NarrativeFalsifiers: merged.NarrativeFalsifiers,
                SubjectIsCoin: merged.SubjectIsCoin),
            ct);

        await Finish(revision, saved.Id, ct);
        return new DecideThesisRevisionResult(ThesisRevisionOutcome.Confirmed, ThesisRevisionDto.From(revision), saved);
    }

    private async Task<DecideThesisRevisionResult> ConfirmCloseAsync(
        DecideThesisRevisionCommand command, ThesisRevision revision, CancellationToken ct)
    {
        var thesis = await theses.FindAsync(command.UserId, revision.SubjectId, ct)
            ?? throw new InvalidThesisRevisionException("the thesis no longer exists; reject this proposal.");
        var prior = ThesisVersion.Of(thesis);

        if (!await deleteThesis.Handle(new DeleteThesisCommand(command.UserId, thesis.Id), ct))
        {
            throw new InvalidThesisRevisionException("the thesis no longer exists; reject this proposal.");
        }

        await recorder.RecordAuditedAsync(
            command.UserId, ThesisSubjectType.Thesis, thesis.Id, thesis.Ticker, ThesisEventType.Closed,
            ThesisEventOrigin.User, new ThesisAudit(prior, null, ConfirmedRationale(revision), revision.Evidence),
            ConfirmedRationale(revision), ct);

        await Finish(revision, thesis.Id, ct);
        return new DecideThesisRevisionResult(ThesisRevisionOutcome.Confirmed, ThesisRevisionDto.From(revision));
    }

    private async Task<DecideThesisRevisionResult> ConfirmDismissBreakAsync(
        DecideThesisRevisionCommand command, ThesisRevision revision, CancellationToken ct)
    {
        var thesis = await theses.FindAsync(command.UserId, revision.SubjectId, ct)
            ?? throw new InvalidThesisRevisionException("the thesis no longer exists; reject this proposal.");
        if (thesis.BrokenReason != revision.Proposed.DismissedBreak)
        {
            throw new InvalidThesisRevisionException(
                "the break changed since this was proposed; reject this proposal and rule on the current evidence.");
        }

        await dismissBreak.Handle(
            new DismissThesisBreakCommand(command.UserId, thesis.Id, ConfirmedRationale(revision)), ct);

        await Finish(revision, thesis.Id, ct);
        return new DecideThesisRevisionResult(ThesisRevisionOutcome.Confirmed, ThesisRevisionDto.From(revision), ToDto(thesis));
    }

    private async Task Finish(ThesisRevision revision, Guid resultThesisId, CancellationToken ct)
    {
        revision.ResultThesisId = resultThesisId;
        await revisions.UpdateAsync(revision, ct);
    }

    private async Task ReleaseClaimAsync(ThesisRevision revision)
    {
        revision.Status = await revisions.ReleaseClaimAsync(revision.UserId, revision.Id, CancellationToken.None);
        revision.DecisionNote = null;
        if (revision.Status == ThesisRevisionStatus.Pending)
        {
            revision.DecidedAt = null;
        }
    }

    private static string ConfirmedRationale(ThesisRevision revision)
        => $"Owner confirmed {revision.ProposedBy} proposal {revision.Id}: {revision.Rationale}";

    private static ThesisDto ToDto(InvestmentThesis thesis) => new(
        thesis.Id, thesis.Ticker, thesis.ThesisText,
        thesis.KeyDataPoints, thesis.Catalysts, thesis.InvalidationTriggers,
        thesis.CreatedAt, thesis.UpdatedAt, thesis.BrokenAt, thesis.BrokenReason, thesis.EntryPrice,
        ThesisEventOrigin.User.ToString(), thesis.NarrativeFalsifiers.ToList());
}
