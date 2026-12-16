namespace FinanceSentry.Modules.Research.Domain.Repositories;

using FinanceSentry.Modules.Research.Domain.Recommendations;

public interface IRecommendationRepository
{
    Task<Recommendation?> GetAsync(Guid userId, Guid id, CancellationToken ct = default);

    /// <summary>The live (not yet expired) pending proposal on the ticker, untracked.</summary>
    Task<Recommendation?> FindPendingAsync(Guid userId, string ticker, CancellationToken ct = default);

    /// <summary>Live (not yet expired) pending proposals, oldest first.</summary>
    Task<IReadOnlyList<Recommendation>> ListPendingAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Proposals that left Pending on or after <paramref name="since"/> (decided, expired or superseded), newest first.</summary>
    Task<IReadOnlyList<Recommendation>> ListClosedSinceAsync(Guid userId, DateTimeOffset since, CancellationToken ct = default);

    /// <summary>The pending proposal on the ticker, for the rule sweep. Opts out of the Owner query filter.</summary>
    Task<Recommendation?> FindPendingUnscopedAsync(Guid userId, string ticker, CancellationToken ct = default);

    /// <summary>
    /// Whether a proposal on the ticker for the same trigger was made since <paramref name="since"/>, in any status -
    /// the rule sweep's cooldown, so a rejected or expired proposal is not put again the next morning. Opts out of the
    /// Owner query filter.
    /// </summary>
    Task<bool> ExistsForTriggerSinceUnscopedAsync(
        Guid userId, string ticker, RecommendationTriggerKind kind, string triggerRef, DateTimeOffset since,
        CancellationToken ct = default);

    /// <summary>Every user's pending proposals past their expiry. Opts out of the Owner query filter.</summary>
    Task<IReadOnlyList<Recommendation>> ListExpiredUnscopedAsync(DateTimeOffset asOf, CancellationToken ct = default);

    /// <summary>Every user's decided proposals whose outcome is still open. Opts out of the Owner query filter.</summary>
    Task<IReadOnlyList<Recommendation>> ListOutcomeOpenUnscopedAsync(CancellationToken ct = default);

    /// <summary>
    /// Every one of the user's proposals that left Pending (decided, expired or superseded), for the Ledger scoreboard,
    /// which the weekly brief reads with no person in scope. Opts out of the Owner query filter.
    /// </summary>
    Task<IReadOnlyList<Recommendation>> ListClosedUnscopedAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Inserts a pending proposal. Throws <see cref="Exceptions.RecommendationConflictException"/> when another pending
    /// proposal on the ticker landed first (the partial unique index), or when <paramref name="supersedes"/> is no longer
    /// pending. <paramref name="supersedes"/>, an already-changed row, is settled with a conditional update in the same
    /// transaction, so a decision that landed first is kept and a failed insert leaves the row as it was.
    /// </summary>
    Task AddPendingAsync(Recommendation recommendation, Recommendation? supersedes = null, CancellationToken ct = default);

    /// <summary>
    /// Records the owner's decision with one conditional write, only while the row is Pending and not past its expiry.
    /// Returns false when a second decision, the expiry or a newer proposal got there first; nothing is written then.
    /// </summary>
    Task<bool> TryClaimAsync(
        Guid userId, Guid id, RecommendationStatus status, string? note, DateTimeOffset decidedAt,
        RecommendationExecution execution, CancellationToken ct = default);

    /// <summary>
    /// Expires the row with one conditional write, only while it is Pending. Returns false when a decision, a newer
    /// proposal or another expiry got there first. Opts out of the Owner query filter; the caller passes the owner.
    /// </summary>
    Task<bool> TryExpireUnscopedAsync(Guid userId, Guid id, CancellationToken ct = default);

    /// <summary>Saves a changed row that has already left Pending (the outcome job). Jobs write with no person in scope; SaveChanges is not filtered.</summary>
    Task UpdateAsync(Recommendation recommendation, CancellationToken ct = default);
}
