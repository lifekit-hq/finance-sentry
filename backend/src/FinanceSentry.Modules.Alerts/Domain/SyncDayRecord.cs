namespace FinanceSentry.Modules.Alerts.Domain;

using FinanceSentry.Core.Auth;

/// <summary>
/// One sync subject's attempts on one UTC day, folded into the three facts the sync streak needs
/// (<see cref="FinanceSentry.Core.Connections.SyncStreakCalculator"/>). Unique per subject and day.
/// </summary>
public class SyncDayRecord : IUserOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }

    /// <summary>The provider, as the health log names it (<c>monobank</c>, <c>ibkr</c>, ...).</summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>The row kind that carries the connection's health (<c>BankAccount</c>, <c>IBKRCredential</c>, ...).</summary>
    public string Kind { get; set; } = string.Empty;

    public Guid SubjectId { get; set; }
    public DateOnly Day { get; set; }
    public bool Succeeded { get; set; }
    public bool ConsentLapse { get; set; }
    public string? OwnerActionCode { get; set; }
}
