namespace FinanceSentry.Modules.Companion.Domain.Ports;

using System.Data.Common;

/// <summary>
/// Published write port (#1561): acknowledges one outbox event on a transaction another module opened, so its own
/// write and the ack commit or roll back together. Implemented inside Companion.
/// </summary>
public interface IOutboxAcknowledger
{
    /// <summary>Marks the user's event Delivered inside <paramref name="transaction"/>; the caller commits.</summary>
    Task MarkDeliveredAsync(Guid userId, Guid eventId, DbTransaction transaction, CancellationToken ct = default);
}
