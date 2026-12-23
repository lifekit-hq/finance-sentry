namespace FinanceSentry.Modules.Alerts.Application.SyncFailures;

using FinanceSentry.Core.Connections;

/// <summary>
/// One moment a sync was judged failing, as queued for filing. Hangfire stores it, and it holds only what may appear in a
/// public issue plus the owner's id, which is used to read the streak and never written out. It deliberately carries no
/// exception text, label or account number.
/// </summary>
public sealed record SyncFailureReport(
    string Provider,
    string Kind,
    Guid SubjectId,
    Guid UserId,
    FailureClass FailureClass,
    string? Code,
    ConnectionHealthState State,
    int ConsecutiveFailures,
    DateTimeOffset FailingSince);
