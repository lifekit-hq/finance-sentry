namespace FinanceSentry.Integration;

using System.Data.Common;
using FinanceSentry.Modules.Companion.Domain.Ports;
using FinanceSentry.Modules.Events.Domain.Ports;

/// <summary><see cref="IEventDeliveryAcknowledger"/> over the Companion module's published <see cref="IOutboxAcknowledger"/> port.</summary>
public sealed class EventsDeliveryAcknowledgerAdapter(IOutboxAcknowledger outbox) : IEventDeliveryAcknowledger
{
    public Task AcknowledgeAsync(Guid userId, Guid eventId, DbTransaction transaction, CancellationToken ct = default)
        => outbox.MarkDeliveredAsync(userId, eventId, transaction, ct);
}
