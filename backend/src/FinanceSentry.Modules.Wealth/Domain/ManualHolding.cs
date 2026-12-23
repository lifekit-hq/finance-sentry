namespace FinanceSentry.Modules.Wealth.Domain;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Domain;
using FinanceSentry.Core.Interfaces;

/// <summary>
/// A value the person typed in for wealth no provider reads (a Steam wallet). Only the account export and purge touch it now; the entity stays mapped until its table is dropped.
/// </summary>
public sealed class ManualHolding : IHasUpdatedAt, IUserOwned
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string Label { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public DateOnly AsOf { get; private set; }
    public Convertibility Convertibility { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>When the person removed the entry; a removed entry stays stored.</summary>
    public DateTimeOffset? RemovedAt { get; private set; }

    /// <summary>A typed-in figure is an estimate by definition (L3), so it is not stored.</summary>
    public Reliability Reliability => Reliability.L3Estimated;

    private ManualHolding() { }

    public static ManualHolding Create(
        Guid userId, string label, decimal amount, string currency, DateOnly asOf, Convertibility convertibility)
    {
        var holding = new ManualHolding
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        };
        holding.Update(label, amount, currency, asOf, convertibility);
        return holding;
    }

    public void Update(string label, decimal amount, string currency, DateOnly asOf, Convertibility convertibility)
    {
        Label = label.Trim();
        Amount = amount;
        Currency = currency.ToUpperInvariant();
        AsOf = asOf;
        Convertibility = convertibility;
    }

    public void Remove()
    {
        RemovedAt = DateTimeOffset.UtcNow;
    }
}

/// <summary>The bounds a manual holding is validated against and stored in.</summary>
public static class ManualHoldingLimits
{
    public const int LabelMaxLength = 100;

    /// <summary>Below the 18,2 money column's ceiling.</summary>
    public const decimal MaxAmount = 1_000_000_000_000m;
}
