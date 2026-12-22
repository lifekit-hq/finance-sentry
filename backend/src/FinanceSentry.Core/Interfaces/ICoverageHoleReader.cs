namespace FinanceSentry.Core.Interfaces;

/// <summary>
/// A period in which an account's day-to-day spend stopped reaching us while its syncs kept succeeding: the spend moved
/// somewhere we do not see (a card or account that is not connected, cash). <see cref="To"/> is null while the hole is
/// still open. Both ends are inclusive days.
/// </summary>
public sealed record CoverageHoleSpan(Guid AccountId, DateOnly From, DateOnly? To)
{
    /// <summary>Whether <paramref name="day"/> falls inside the hole.</summary>
    public bool Covers(DateOnly day) => day >= From && (To is null || day <= To);

    /// <summary>Whether any day of <c>[from, to]</c> falls inside the hole.</summary>
    public bool Overlaps(DateOnly from, DateOnly to) => from <= (To ?? DateOnly.MaxValue) && to >= From;
}

/// <summary>
/// The one rule for when a period counts as a coverage gap, shared by every spend reader (cashflow report, budget
/// estimates, projections): hole days inside it must total <see cref="MinGapDays"/> or more. A hole that touches only
/// the edge of a month (August 2026: one day) leaves that month's spend whole, so it must not drop the month.
/// </summary>
public static class CoverageGap
{
    public const int MinGapDays = 7;

    /// <summary>Whether the distinct days of <c>[from, to]</c> inside any hole total <see cref="MinGapDays"/> or more.</summary>
    public static bool IsGap(IReadOnlyList<CoverageHoleSpan> holes, DateOnly from, DateOnly to)
    {
        var covered = new HashSet<DateOnly>();
        foreach (var h in holes)
        {
            var start = h.From > from ? h.From : from;
            var end = h.To is { } t && t < to ? t : to;
            for (var d = start; d <= end; d = d.AddDays(1))
                covered.Add(d);
        }
        return covered.Count >= MinGapDays;
    }
}

/// <summary>
/// The published read of the coverage sentinel's holes. A budget or an estimate that learns from past months reads it to
/// skip the holes instead of treating a quiet period as a frugal one.
/// </summary>
public interface ICoverageHoleReader
{
    /// <summary>
    /// The user's holes that overlap <c>[from, to]</c>, open ones included, oldest first. Names the user explicitly, so
    /// it is safe from a job with no principal.
    /// </summary>
    Task<IReadOnlyList<CoverageHoleSpan>> GetHolesAsync(
        Guid userId, DateOnly from, DateOnly to, CancellationToken ct = default);
}
