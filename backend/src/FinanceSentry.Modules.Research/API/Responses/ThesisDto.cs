namespace FinanceSentry.Modules.Research.API.Responses;

using FinanceSentry.Modules.Research.Domain;

public record ThesisDto(
    Guid Id,
    string Ticker,
    string ThesisText,
    IReadOnlyList<ThesisDataPoint> KeyDataPoints,
    IReadOnlyList<ThesisCatalyst> Catalysts,
    IReadOnlyList<ThesisInvalidationTrigger> InvalidationTriggers,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? BrokenAt,
    string? BrokenReason,
    decimal? EntryPrice = null,
    // Who made the last write: "User" (the owner's session) or "Ledger" (its service token).
    string Origin = "User",
    // Free-text kill-switches outside the metric vocabulary; model-checked on each review, never monitored.
    IReadOnlyList<string>? NarrativeFalsifiers = null,
    // The owner's record that the ticker names a coin, priced under its dollar pair (SOL-USD).
    bool SubjectIsCoin = false,
    // The listed symbol priced in place of a ticker that names no instrument (CRYPTO on BITW); null for none.
    string? PriceProxyTicker = null);
