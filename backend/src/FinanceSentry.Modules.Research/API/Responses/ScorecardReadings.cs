namespace FinanceSentry.Modules.Research.API.Responses;

using FinanceSentry.Modules.Research.Domain.Scoring;

/// <summary>
/// The three readings a verdict word of rules version 3 comes from, side by side: Business, the price tag and the timing
/// note. There is no blended score over them. Enums cross as their names.
/// </summary>
public sealed record ScorecardBusinessCheck(
    string Id,
    string State,
    int? Score,
    bool Failed,
    string Detail,
    IReadOnlyDictionary<string, string?> Inputs);

/// <summary>
/// Business: the 0 to 100 average of the scored checks, or null with <see cref="UnreadReason"/>. <see cref="CapReason"/>
/// (<c>strength_failed</c> or <c>cash_burn_no_profit</c>) says the score was held below the BUY bar.
/// </summary>
public sealed record ScorecardBusinessAxis(
    int? Score,
    int YearsRead,
    string? CapReason,
    string? UnreadReason,
    IReadOnlyList<ScorecardBusinessCheck> Checks)
{
    public static ScorecardBusinessAxis From(BusinessReading reading) => new(
        reading.Score,
        reading.YearsRead,
        reading.CapReason,
        reading.UnreadReason,
        reading.Checks.Select(c => new ScorecardBusinessCheck(c.Id, c.State.ToString(), c.Score, c.Failed, c.Detail, c.Inputs)).ToList());
}

/// <summary>
/// The price tag: <see cref="Class"/> (<c>Cheap</c>, <c>Fair</c>, <c>Rich</c>, <c>Unread</c>), what it rests on
/// (<see cref="Basis"/>, a <see cref="PriceTagBases"/> code), the fair-value range in the quote currency and, for a Rich
/// share, the price below which it turns BUY.
/// </summary>
public sealed record ScorecardPriceTagAxis(
    string Class,
    string Basis,
    decimal? Price,
    decimal? FairLow,
    decimal? FairHigh,
    decimal? DcfLow,
    decimal? DcfHigh,
    decimal? PeerValue,
    decimal? OwnHistoryPremiumPct,
    decimal? TurnsBuyBelow,
    string? Currency,
    string Reason,
    string? DcfReason = null,
    string? DcfDetail = null,
    string? PeerReason = null)
{
    public static ScorecardPriceTagAxis From(PriceTagReading reading) => new(
        reading.Class.ToString(), reading.Basis, reading.Price, reading.FairLow, reading.FairHigh, reading.DcfLow, reading.DcfHigh,
        reading.PeerValue, reading.OwnHistoryPremiumPct, reading.TurnsBuyBelow, reading.Currency, reading.Reason,
        reading.DcfReason, reading.DcfDetail, reading.PeerReason);
}

/// <summary>The timing note: <see cref="Note"/> is <c>falling</c>, <c>stretched</c>, <c>steady</c> or <c>unread</c>. It never decides the word.</summary>
public sealed record ScorecardTimingAxis(int? Score, string? Crowding, string Note, string Reason)
{
    public static ScorecardTimingAxis From(TimingReading reading) =>
        new(reading.Score, reading.Crowding, reading.Note, reading.Reason);
}
