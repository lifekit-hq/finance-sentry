namespace FinanceSentry.Modules.Alerts.Domain;

public static class AlertType
{
    /// <summary>
    /// Research and radar notices: Ledger's alert read (<c>list_active_alerts</c>) returns them and their rows are still
    /// stored, but the in-app feed and its unread count leave them out. Their findings show on the Research and Radar pages.
    /// </summary>
    public static readonly IReadOnlyList<string> DigestOnly =
    [
        MarketStructure, NewsCluster, ThesisBroken, Opportunity, EarningsAhead, FilingLanded, ThesisReviewDue,
        CandidateReviewDue, AnalystRatingChange, MacroEventAhead, MacroEventReleased,
    ];

    public const string LowBalance = "LowBalance";
    public const string SyncFailure = "SyncFailure";
    /// <summary>
    /// Retired by 044 in favour of <see cref="CategorySpike"/> — nothing generates it any more. The
    /// constant stays so alerts already stored under it keep resolving to a known type.
    /// </summary>
    public const string UnusualSpend = "UnusualSpend";
    public const string ThesisBroken = "ThesisBroken";
    public const string MarketStructure = "MarketStructure";
    public const string PolicyViolation = "PolicyViolation";
    public const string Opportunity = "Opportunity";
    public const string ConsentExpiring = "ConsentExpiring";
    /// <summary>
    /// A connection, or one account, of a provider the connection-health policy drives has been failing long enough to go
    /// Dormant: the one notice that it may be closed. Raised once per reference, ever; resolved when it syncs again.
    /// </summary>
    public const string ConnectionDormant = "ConnectionDormant";
    /// <summary>
    /// A bank account was retired (the provider stopped listing it, or a reissued card replaced it): the one info notice,
    /// raised at the retirement. It rides the digest and never pushes.
    /// </summary>
    public const string AccountRetired = "AccountRetired";
    /// <summary>
    /// An account's day-to-day spend has nearly stopped while its syncs succeed: the spend may be moving through an account
    /// the app does not see (the coverage sentinel). Resolved when the spend flows again.
    /// </summary>
    public const string CoverageGap = "CoverageGap";
    /// <summary>
    /// The operational-alert type. Failing jobs no longer raise it (the Grafana rule on
    /// <c>finance_job_consecutive_failures</c> replaced that, #935); the silent-detector alert still does, and
    /// rows already stored under it keep resolving to a known type.
    /// </summary>
    public const string JobFailure = "JobFailure";
    public const string PerformanceBrief = "PerformanceBrief";
    public const string CashShortfall = "CashShortfall";
    public const string PriceHike = "PriceHike";
    public const string DuplicateCharge = "DuplicateCharge";
    public const string CategorySpike = "CategorySpike";
    public const string FxSpread = "FxSpread";
    public const string RebalanceProposal = "RebalanceProposal";
    public const string CashSweepProposal = "CashSweepProposal";
    public const string EarningsAhead = "EarningsAhead";
    public const string FilingLanded = "FilingLanded";
    public const string NewsCluster = "NewsCluster";
    public const string BudgetBreach = "BudgetBreach";
    public const string FamilyStatement = "FamilyStatement";
    public const string FireBrief = "FireBrief";
    public const string PolicyReview = "PolicyReview";
    public const string PolicyReviewMissed = "PolicyReviewMissed";
    public const string RelativeUnderperformance = "RelativeUnderperformance";
    public const string AnalystRatingChange = "AnalystRatingChange";
    /// <summary>A high-importance macro release is coming up (#1091); raised once per release, ever.</summary>
    public const string MacroEventAhead = "MacroEventAhead";
    /// <summary>A high-importance macro release is out (#1091); raised once per release, ever.</summary>
    public const string MacroEventReleased = "MacroEventReleased";
    /// <summary>
    /// Something deterministic happened to a thesis's name (a filing, a passed earnings or catalyst date, a news cluster,
    /// a break or an unbreak): Ledger should take a fresh look at the thesis. Raised once ever per (thesis, source,
    /// reference); the message carries the subject id and evidence references (<c>ReviewDueMessage</c>).
    /// </summary>
    public const string ThesisReviewDue = "ThesisReviewDue";
    /// <summary>The same notice for an Active candidate that has no thesis yet (a watchlist name); same once-ever identity.</summary>
    public const string CandidateReviewDue = "CandidateReviewDue";
}
