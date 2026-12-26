namespace FinanceSentry.Modules.Research.API.Responses;

using FinanceSentry.Modules.Research.Domain.Scoring;

/// <summary>
/// The verdict-coverage audit (#1413, plan #1273): one row per held, thesis, watched or coverage symbol, with the state of
/// every axis and section a verdict reads and, where a section has no usable data, a gap reason from the closed
/// <see cref="VerdictCoverageGap"/>. Computed at request time from the owner's own readers and persisted nowhere. It is
/// a read of what the verdict could see, not a recommendation: nothing here acts on a price or a word.
/// <see cref="SymbolCount"/> is the whole universe's size; <see cref="Rows"/> are the symbols from <see cref="Offset"/>
/// this call read before its cap or its time budget, and <see cref="Truncated"/> says symbols after them were left out:
/// <see cref="NextOffset"/> is where the next call continues, null once the last symbol is read.
/// <see cref="DossierSkipped"/> is how many rows had no dossier read because the opt-in pass is bounded
/// (<see cref="Application.Queries.GetVerdictCoverageAuditQuery.MaxDossierSymbols"/>); 0 when the pass is off or nothing was skipped.
/// </summary>
public sealed record VerdictCoverageAudit(
    DateTimeOffset GeneratedAt,
    int SymbolCount,
    bool Truncated,
    IReadOnlyList<VerdictCoverageRow> Rows,
    int DossierSkipped = 0,
    int Offset = 0,
    int? NextOffset = null);

/// <summary>
/// One symbol of the audit. <see cref="Origins"/> are the lists it came from (<see cref="VerdictCoverageOrigins"/>).
/// <see cref="Universe"/> is whether the Radar universe takes it. Each other section is a <see cref="CoverageSection"/>.
/// <see cref="Bars"/> is what the price history holds (null when it holds none), <see cref="Fund"/> what the holdings source
/// says about a name whose valuation does not apply (null when it was not asked), and <see cref="Dossier"/> the dossier
/// sections that came back empty because their read threw (<see cref="VerdictCoverageGap.SectionThrew"/>, the names in the detail;
/// null unless the request opted in and the row was within the bound).
/// </summary>
public sealed record VerdictCoverageRow(
    string Symbol,
    IReadOnlyList<string> Origins,
    CoverageBookFacts Book,
    CoverageSection Universe,
    CoverageSection Structure,
    CoverageSection Fundamentals,
    CoverageSection Valuation,
    CoverageSection Peers,
    CoverageSection LookThrough,
    CoverageVerdict Verdict,
    CoverageBars? Bars = null,
    CoverageFund? Fund = null,
    CoverageSection? Dossier = null);

/// <summary>
/// What the holdings feed knows about the symbol; <see cref="Gap"/> is <see cref="VerdictCoverageGap.SourceMissing"/> when it has no brokerage row.
/// <see cref="ListingExchange"/> is the exchange the Flex feed reported (null when none has synced, or the symbol is not held).
/// </summary>
public sealed record CoverageBookFacts(
    string? Provider, string? InstrumentType, string? AssetClass, VerdictCoverageGap? Gap, string? ListingExchange = null);

/// <summary>One section's state: <see cref="Gap"/> null means read; <see cref="Detail"/> is a short fact (a lens, a count, an exception type).</summary>
public sealed record CoverageSection(VerdictCoverageGap? Gap, string? Detail = null);

/// <summary>The daily bars stored for the symbol in the reader's lookback window: how many, and the date of the newest.</summary>
public sealed record CoverageBars(int Count, DateOnly? LastDate);

/// <summary>
/// The fund-holdings source's answer: <see cref="Kind"/> is <c>Fund</c>, <c>NotAFund</c> or <c>Unknown</c> (could not tell),
/// <see cref="HoldingsSource"/> the list's origin (<c>yahoo</c>, <c>issuer</c>), <see cref="HoldingsCount"/> how many holdings it listed.
/// </summary>
public sealed record CoverageFund(string Kind, string? HoldingsSource, int HoldingsCount);

/// <summary>
/// The verdict the scorecard read gave, or <see cref="VerdictCoverageGap.ScorecardThrew"/> with the exception type in
/// <see cref="Detail"/>. <see cref="BusinessScore"/>, <see cref="PriceTag"/> (Cheap, Fair, Rich or Unread) and
/// <see cref="Timing"/> (falling, stretched, steady or unread) are the readings the word came from, side by side; the timing
/// note decides no word. Null for a fund, which is read through its holdings.
/// </summary>
public sealed record CoverageVerdict(
    string? Word,
    string? FiredRuleId,
    string? WaitReason,
    VerdictCoverageGap? Gap,
    string? Detail = null,
    int? BusinessScore = null,
    string? PriceTag = null,
    string? Timing = null);

/// <summary>The lists a symbol of the audit came from.</summary>
public static class VerdictCoverageOrigins
{
    public const string Held = "held";
    public const string Thesis = "thesis";
    public const string Watched = "watched";
    public const string Coverage = "coverage";
}
