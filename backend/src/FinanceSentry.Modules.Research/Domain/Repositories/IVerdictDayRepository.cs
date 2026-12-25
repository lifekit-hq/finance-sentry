namespace FinanceSentry.Modules.Research.Domain.Repositories;

using FinanceSentry.Modules.Research.Domain.Scoring;

public interface IVerdictDayRepository
{
    /// <summary>
    /// Writes the row, replacing the one already stored for the same user, ticker and day, so a rerun never duplicates.
    /// Runs outside a request, so it is not owner-scoped.
    /// </summary>
    Task UpsertUnscopedAsync(VerdictDay row, CancellationToken ct = default);

    Task<IReadOnlyList<VerdictDay>> ListUnscopedAsync(Guid userId, DateOnly from, DateOnly to, CancellationToken ct = default);
}
