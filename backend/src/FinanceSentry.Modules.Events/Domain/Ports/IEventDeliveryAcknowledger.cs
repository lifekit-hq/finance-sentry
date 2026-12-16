namespace FinanceSentry.Modules.Events.Domain.Ports;

using System.Data.Common;

/// <summary>Marks a fired event delivered in the companion outbox (adapter over the Companion module).</summary>
public interface IEventDeliveryAcknowledger
{
    /// <summary>Marks the user's event delivered inside <paramref name="transaction"/>; the caller commits.</summary>
    Task AcknowledgeAsync(Guid userId, Guid eventId, DbTransaction transaction, CancellationToken ct = default);
}
