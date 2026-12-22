using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FinanceSentry.Infrastructure.Persistence;

/// <summary>
/// Write helpers for read-then-write sequences that two jobs or requests can interleave.
/// </summary>
public static class ConcurrentWrites
{
    /// <summary>
    /// Saves <paramref name="entity"/> without rewriting the columns its caller did not change. <c>DbSet.Update</c>
    /// marks every column modified, so a row another writer changed after this one read it (a sync claim, a key
    /// rotation, a reauth, a disconnect) is put back to what this writer read. A tracked entity is left to change detection,
    /// which writes only the properties that differ from the values read; one this context never loaded has no such
    /// baseline and is written whole, as <c>Update</c> would.
    /// </summary>
    public static void UpdateChangedColumns<T>(this DbSet<T> set, T entity) where T : class
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(entity);

        if (set.Entry(entity).State == EntityState.Detached)
            set.Update(entity);
    }

    /// <summary>
    /// Runs a read-then-insert once more when it lost the race to a unique index: the loser's inserts are dropped
    /// from their context, and the second run finds the winner's row and updates it instead. A second loss
    /// propagates, since it means the index is hit by something other than this race.
    /// </summary>
    public static async Task<T> RetryOnUniqueViolationAsync<T>(Func<Task<T>> write)
    {
        ArgumentNullException.ThrowIfNull(write);

        try
        {
            return await write();
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            foreach (var entry in ex.Entries.Where(e => e.State == EntityState.Added))
                entry.State = EntityState.Detached;

            return await write();
        }
    }

    /// <summary>
    /// Removes the entity and saves; false when another writer removed its row first, so a second delete completes
    /// instead of failing on the row it no longer finds.
    /// </summary>
    public static async Task<bool> RemoveIfPresentAsync(this DbContext context, object entity, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(entity);

        context.Remove(entity);
        try
        {
            await context.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            context.Entry(entity).State = EntityState.Detached;
            return false;
        }
    }

    /// <summary>
    /// Runs <paramref name="write"/> only while <paramref name="row"/> still matches, holding its row locks until the
    /// write commits: whoever changes that row meanwhile (a disconnect) waits, then sees what was written and can
    /// remove it, and once their change is committed nothing is written. <paramref name="hold"/> is an update that
    /// sets a column to the value the query already requires, which is how the rows are locked. A provider without
    /// transactions (the in-memory one) only checks the row before writing.
    /// </summary>
    public static async Task<bool> WriteWhileHeldAsync<T>(
        this DbContext context,
        IQueryable<T> row,
        Func<IQueryable<T>, CancellationToken, Task<int>> hold,
        Func<Task> write,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(hold);
        ArgumentNullException.ThrowIfNull(write);

        if (!context.Database.IsRelational())
        {
            if (!await row.AnyAsync(ct))
                return false;

            await write();
            return true;
        }

        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        if (await hold(row, ct) == 0)
            return false;

        await write();
        await transaction.CommitAsync(ct);
        return true;
    }

    public static bool IsUniqueViolation(DbUpdateException ex)
        => ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
