namespace FinanceSentry.Modules.Events.Application.Commands;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Modules.Events.Domain;
using FinanceSentry.Modules.Events.Domain.Ports;
using FinanceSentry.Modules.Events.Domain.Repositories;

/// <summary>
/// Records the reader's judgement on one fired event (feature 049, US3; widened to every companion
/// event kind by feature 687 so a non-alert event, e.g. <c>AnalystAction</c>, can carry a verdict too
/// - a fresh session cannot dedupe on its own memory, only a recorded verdict does. Returns true when
/// written. A foreign or unknown event id, or a blank / over-long verdict writes nothing and returns
/// false - the reader is told, never thrown at. The alert id, when the event has one, is persisted
/// alongside so the verdict outlives the companion row. With <c>Acknowledge</c> the event is also marked
/// delivered, in the same transaction as the verdict.
/// </summary>
public sealed record RecordEventVerdictCommand(
    Guid UserId,
    Guid EventId,
    string Verdict,
    bool Notified,
    bool Acknowledge = false) : ICommand<bool>;

public sealed class RecordEventVerdictCommandHandler(
    IEventDeliveryReader delivery,
    IEventDeliveryAcknowledger acknowledger,
    IEventVerdictRepository verdicts)
    : ICommandHandler<RecordEventVerdictCommand, bool>
{
    public async Task<bool> Handle(RecordEventVerdictCommand command, CancellationToken ct)
    {
        var text = command.Verdict?.Trim() ?? string.Empty;
        if (text.Length == 0 || text.Length > EventVerdict.MaxVerdictLength)
        {
            return false;
        }

        var evt = await delivery.FindAsync(command.UserId, command.EventId, ct);
        if (evt is null)
        {
            return false;
        }

        var verdict = new EventVerdict
        {
            UserId = command.UserId,
            CompanionEventId = command.EventId,
            AlertId = evt.AlertId,
            Verdict = text,
            Notified = command.Notified,
            RecordedAt = DateTimeOffset.UtcNow,
        };

        if (command.Acknowledge)
        {
            await verdicts.UpsertAsync(
                verdict,
                (transaction, token) => acknowledger.AcknowledgeAsync(command.UserId, command.EventId, transaction, token),
                ct);
        }
        else
        {
            await verdicts.UpsertAsync(verdict, ct);
        }

        return true;
    }
}
