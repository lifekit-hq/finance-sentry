namespace FinanceSentry.Modules.Research.Domain.Fundamentals;

/// <summary>
/// A fact a rolling-window fundamentals source served (Yahoo's ~5 quarters and ~4 fiscal years), kept so the period
/// stays readable after the source drops it. Market data, not a person's: no owner. One row per provider, ticker,
/// concept, fiscal period and period end; a value the provider restates overwrites the row.
/// </summary>
public sealed class StoredFundamentalFact
{
    public Guid Id { get; set; }

    /// <summary>The <see cref="SourceProvenance.Provider"/> that served the fact.</summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>Normalized upper-case ticker.</summary>
    public string Ticker { get; set; } = string.Empty;

    public string Concept { get; set; } = string.Empty;

    /// <summary>
    /// <see cref="FundamentalFact.FiscalPeriod"/>, empty when the source gave none: the column is part of the unique
    /// key, and Postgres 14 counts two nulls in a unique index as different values.
    /// </summary>
    public string FiscalPeriod { get; set; } = string.Empty;

    public DateOnly PeriodEnd { get; set; }

    public DateOnly? PeriodStart { get; set; }

    public int? FiscalYear { get; set; }

    public string Label { get; set; } = string.Empty;

    public string Unit { get; set; } = string.Empty;

    public decimal Value { get; set; }

    public string Form { get; set; } = string.Empty;

    public string Taxonomy { get; set; } = string.Empty;

    public string? DocumentUrl { get; set; }

    /// <summary>When the provider served the value this row holds: the first read, or the read that restated it.</summary>
    public DateTimeOffset IngestedAt { get; set; }

    public static StoredFundamentalFact From(string provider, string ticker, FundamentalFact fact, DateTimeOffset servedAt)
    {
        var row = new StoredFundamentalFact
        {
            Provider = provider,
            Ticker = ticker,
            Concept = fact.Concept,
            FiscalPeriod = fact.FiscalPeriod ?? string.Empty,
            PeriodEnd = fact.PeriodEnd,
        };
        row.Overwrite(fact, servedAt);
        return row;
    }

    /// <summary>True when <paramref name="fact"/> reports this period differently from the row.</summary>
    public bool DiffersFrom(FundamentalFact fact)
        => Value != fact.Value
            || Unit != fact.Unit
            || Label != fact.Label
            || PeriodStart != fact.PeriodStart
            || FiscalYear != fact.FiscalYear
            || Form != fact.Form
            || Taxonomy != fact.Taxonomy;

    public void Overwrite(FundamentalFact fact, DateTimeOffset servedAt)
    {
        PeriodStart = fact.PeriodStart;
        FiscalYear = fact.FiscalYear;
        Label = fact.Label;
        Unit = fact.Unit;
        Value = fact.Value;
        Form = fact.Form;
        Taxonomy = fact.Taxonomy;
        DocumentUrl = fact.SourceProvenance?.DocumentUrl;
        IngestedAt = servedAt;
    }

    public FundamentalFact ToFact() => new(
        Ticker,
        Concept,
        Label,
        Unit,
        Value,
        PeriodEnd,
        FiscalPeriod.Length == 0 ? null : FiscalPeriod,
        FiscalYear,
        Form,
        Taxonomy,
        new SourceProvenance(Provider, DocumentUrl, IngestedAt),
        PeriodStart);
}
