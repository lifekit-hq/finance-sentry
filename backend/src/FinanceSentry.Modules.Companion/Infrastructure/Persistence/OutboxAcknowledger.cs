namespace FinanceSentry.Modules.Companion.Infrastructure.Persistence;

using System.Data.Common;
using FinanceSentry.Core.Auth;
using FinanceSentry.Modules.Companion.Domain.Ports;
using FinanceSentry.Modules.Companion.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

public sealed class OutboxAcknowledger(ICurrentUser currentUser) : IOutboxAcknowledger
{
    public async Task MarkDeliveredAsync(
        Guid userId, Guid eventId, DbTransaction transaction, CancellationToken ct = default)
    {
        var connection = transaction.Connection
            ?? throw new InvalidOperationException("The transaction has no open connection.");

        // A context of its own, bound to the caller's connection: a Postgres transaction belongs to one connection,
        // so the scoped CompanionDbContext (with its own connection) could not take part.
        await using var db = new CompanionDbContext(
            new DbContextOptionsBuilder<CompanionDbContext>().UseNpgsql(connection).Options, currentUser);
        await db.Database.UseTransactionAsync(transaction, ct);
        await new CompanionEventRepository(db).MarkDeliveredAsync(userId, [eventId], ct);
    }
}
