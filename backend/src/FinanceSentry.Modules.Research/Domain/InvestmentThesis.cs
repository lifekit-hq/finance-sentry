namespace FinanceSentry.Modules.Research.Domain;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Domain;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;

public class InvestmentThesis : IHasUpdatedAt, IUserOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Ticker { get; set; } = string.Empty;
    public string ThesisText { get; set; } = string.Empty;
    // Anchor for price_drawdown triggers. If null, drawdown falls back to the first daily close on or after CreatedAt.
    public decimal? EntryPrice { get; set; }
    public List<ThesisDataPoint> KeyDataPoints { get; set; } = [];
    public List<ThesisCatalyst> Catalysts { get; set; } = [];
    public List<ThesisInvalidationTrigger> InvalidationTriggers { get; set; } = [];
    // Kill-switches no metric can express (a customer loss, a regulatory ruling). Free text, outside the closed
    // trigger vocabulary: the monitor never evaluates them, Ledger checks them against the news on each review.
    public List<string> NarrativeFalsifiers { get; set; } = [];
    // The owner's record that the ticker names a coin, so its price reads under the dollar pair (SOL-USD) even when
    // no crypto venue of theirs ever recorded it: the bare symbol can be an unrelated listed security (LINK is an
    // equity). False for a listed security, and for a coin a venue already recorded, which reads as one regardless.
    public bool SubjectIsCoin { get; set; }
    // The owner's choice of a listed symbol that stands for a ticker naming no instrument (an umbrella over an asset
    // class, such as CRYPTO priced on BITW), upper-case. Every reader of the subject's price quotes it in the ticker's
    // place, under the same coin rule a ticker passes (SubjectQuoteSymbols). Null: the ticker is priced as itself.
    public string? PriceProxyTicker { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? BrokenAt { get; set; }
    public string? BrokenReason { get; set; }

    // What the monitor could evaluate on its last run (#1375). Written by the monitor alone, through
    // IThesisRepository.SaveMonitorSnapshotAsync, so a run never moves UpdatedAt.
    public ThesisMonitorSnapshot? MonitorSnapshot { get; set; }
}

public record ThesisDataPoint(string Metric, string Direction, decimal Threshold, string Source);

public record ThesisCatalyst(DateOnly Date, string Event);

public record ThesisInvalidationTrigger(
    string Metric,
    string Direction,
    decimal Threshold,
    string? ProxyTicker = null,
    int ConsecutivePeriods = 1,
    ThesisPeriodType PeriodType = ThesisPeriodType.Quarter,
    // relative_return only (#697): the benchmark ticker (e.g. "SPY") and trailing trading-day
    // window the subject's return is measured against.
    string? BenchmarkTicker = null,
    int? WindowDays = null);

public enum ThesisPeriodType
{
    Quarter,
    Annual,
}
