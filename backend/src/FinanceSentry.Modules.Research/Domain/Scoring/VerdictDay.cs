namespace FinanceSentry.Modules.Research.Domain.Scoring;

using FinanceSentry.Core.Auth;

/// <summary>
/// One day's verdict for one held or watchlist share, kept so the word, the rule that fired and the readings it was decided
/// from can be read back later (a scoreboard of each word, a check of the rules against what happened next). One row per
/// user, ticker and UTC day; a second run on the same day replaces the row. Owned by the verdict, not by the nightly funnel.
/// </summary>
public class VerdictDay : IUserOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public string Ticker { get; set; } = string.Empty;

    /// <summary>The UTC day the verdict was read.</summary>
    public DateOnly AsOf { get; set; }

    /// <summary>The word: <c>StrongBuy</c>, <c>Buy</c>, <c>Wait</c>, <c>Avoid</c> or <c>NotScored</c>.</summary>
    public string Word { get; set; } = string.Empty;

    /// <summary>The rule that fired (<see cref="VerdictRules"/> or <see cref="EtfVerdictRules"/> id).</summary>
    public string RuleId { get; set; } = string.Empty;

    public int RulesVersion { get; set; }

    /// <summary>Business, 0 to 100; null when unread (or for a fund).</summary>
    public int? BusinessScore { get; set; }

    /// <summary>The price tag class: <c>Cheap</c>, <c>Fair</c>, <c>Rich</c> or <c>Unread</c>; null for a fund.</summary>
    public string? PriceTag { get; set; }

    /// <summary>Where the share came from: <c>held</c>, <c>watched</c> or <c>held,watched</c>.</summary>
    public string Origin { get; set; } = string.Empty;

    /// <summary>
    /// The readings and their inputs as JSON: the Business checks with their figures, the price tag with the fair-value
    /// range and the price it read, the timing note, and for a fund the look-through.
    /// </summary>
    public string Readings { get; set; } = "{}";

    public DateTimeOffset RecordedAt { get; set; } = DateTimeOffset.UtcNow;
}
