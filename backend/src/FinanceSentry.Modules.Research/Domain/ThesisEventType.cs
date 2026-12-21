namespace FinanceSentry.Modules.Research.Domain;

/// <summary>
/// Lifecycle event type recorded for a thesis, candidate or recommendation (FR-001). <c>Promoted</c>/<c>Rejected</c>/
/// <c>Expired</c> are 019 (Candidate) events; a recommendation (#1069) records <c>Created</c>, then one of
/// <c>Confirmed</c>/<c>Rejected</c>/<c>Expired</c>/<c>Superseded</c>, all on the recommendation itself.
/// </summary>
public enum ThesisEventType
{
    Created,
    Broken,
    Unbroken,
    Closed,
    Promoted,
    Rejected,
    Expired,
    Snapshot,
    Confirmed,
    Superseded,

    /// <summary>A saved thesis was revised (its <see cref="ThesisEvent.Audit"/> holds the prior and new version).</summary>
    Revised,

    /// <summary>A revision was reverted to the prior version it recorded.</summary>
    Reverted,

    /// <summary>
    /// A thesis was reviewed and nothing in it changed (#1518): <see cref="ThesisEvent.DecisionNote"/> holds the verdict,
    /// <see cref="ThesisEvent.Audit"/> the reasoning and evidence. Price-stamped, so the review can be graded later.
    /// </summary>
    Reviewed,
    /// <summary>
    /// The owner ruled a thesis break invalid (#1612). <see cref="ThesisEvent.DecisionNote"/> holds the break text the
    /// monitor stored (the trigger and the evidence), which is what the monitor matches a later breach against; the
    /// audit holds the owner's reason. Not price-stamped: it is a ruling, not a point on the track-record curve.
    /// </summary>
    BreakDismissed,
}
