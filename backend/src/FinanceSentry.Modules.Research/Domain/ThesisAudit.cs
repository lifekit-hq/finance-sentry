namespace FinanceSentry.Modules.Research.Domain;

/// <summary>
/// The audit payload of a <see cref="ThesisEvent"/> (jsonb): the thesis as it stood before and after the write,
/// why it was made and what it rested on. A revision is reversible from <see cref="Prior"/>.
/// </summary>
public sealed record ThesisAudit(
    ThesisVersion? Prior,
    ThesisVersion? New,
    string? Rationale,
    ThesisEvidenceRefs? Evidence,
    Guid? RevertsEventId = null);

/// <summary>The restorable content of an <see cref="InvestmentThesis"/> (everything a revision can change).</summary>
public sealed record ThesisVersion(
    string Ticker,
    string ThesisText,
    decimal? EntryPrice,
    IReadOnlyList<ThesisDataPoint> KeyDataPoints,
    IReadOnlyList<ThesisCatalyst> Catalysts,
    IReadOnlyList<ThesisInvalidationTrigger> InvalidationTriggers,
    // Null in an audit written before narrative falsifiers existed; those theses had none.
    IReadOnlyList<string>? NarrativeFalsifiers = null,
    // Null in an audit written before the coin record existed; those theses were not recorded as coins.
    bool? SubjectIsCoin = null,
    // Null when the ticker is priced as itself, as every thesis was before the stand-in existed.
    string? PriceProxyTicker = null)
{
    public static ThesisVersion Of(InvestmentThesis thesis) => new(
        thesis.Ticker,
        thesis.ThesisText,
        thesis.EntryPrice,
        thesis.KeyDataPoints.ToList(),
        thesis.Catalysts.ToList(),
        thesis.InvalidationTriggers.ToList(),
        thesis.NarrativeFalsifiers.ToList(),
        thesis.SubjectIsCoin,
        thesis.PriceProxyTicker);

    /// <summary>Structural equality (the lists compare by element), which the record's own equality does not give.</summary>
    public bool SameContentAs(ThesisVersion other) =>
        Ticker == other.Ticker
        && ThesisText == other.ThesisText
        && EntryPrice == other.EntryPrice
        && KeyDataPoints.SequenceEqual(other.KeyDataPoints)
        && Catalysts.SequenceEqual(other.Catalysts)
        && InvalidationTriggers.SequenceEqual(other.InvalidationTriggers)
        && (NarrativeFalsifiers ?? []).SequenceEqual(other.NarrativeFalsifiers ?? [])
        && (SubjectIsCoin ?? false) == (other.SubjectIsCoin ?? false)
        && PriceProxyTicker == other.PriceProxyTicker;

    public void ApplyTo(InvestmentThesis thesis)
    {
        thesis.Ticker = Ticker;
        thesis.ThesisText = ThesisText;
        thesis.EntryPrice = EntryPrice;
        thesis.KeyDataPoints = KeyDataPoints.ToList();
        thesis.Catalysts = Catalysts.ToList();
        thesis.InvalidationTriggers = InvalidationTriggers.ToList();
        thesis.NarrativeFalsifiers = (NarrativeFalsifiers ?? []).ToList();
        thesis.SubjectIsCoin = SubjectIsCoin ?? false;
        thesis.PriceProxyTicker = PriceProxyTicker;
    }
}

/// <summary>What a write rested on: references into the stored research, so the audit can be checked against it.</summary>
public sealed record ThesisEvidenceRefs(
    IReadOnlyList<string>? NewsArticleIds = null,
    IReadOnlyList<string>? FilingAccessions = null,
    IReadOnlyList<string>? EventIds = null,
    string? FundamentalsAsOf = null);
