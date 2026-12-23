namespace FinanceSentry.Modules.Wealth.Domain;

using System.Text.Json.Serialization;
using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Domain;
using FinanceSentry.Infrastructure.Auditing;

/// <summary>What a dated career-money event does to the monthly saving (#454 S5). Serialized by name.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CareerEventKind>))]
public enum CareerEventKind
{
    /// <summary>Income changes from the date on by a signed monthly amount (a raise is positive, a cut negative).</summary>
    IncomeStep,

    /// <summary>A single amount received on the date (a bonus, a payout).</summary>
    OneOffIn,

    /// <summary>A single amount spent on the date.</summary>
    OneOffOut,

    /// <summary>Income falls by a positive monthly amount from the date through the end date.</summary>
    Leave,
}

/// <summary>
/// A dated life-money event the person entered (#454 S5). Only the account export and purge touch it now; the entity stays mapped until its table is dropped.
/// <see cref="Label"/>, <see cref="Amount"/> and <see cref="Note"/> are field-encrypted (the columns hold ciphertext).
/// </summary>
[AuditedProfileData(ResourceTypeName)]
public sealed class CareerEvent : IHasUpdatedAt, IUserOwned
{
    /// <summary>The resource type the audit trail records for a write of this entity.</summary>
    public const string ResourceTypeName = "career_event";

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public CareerEventKind Kind { get; private set; }
    public DateOnly Date { get; private set; }

    /// <summary>The last day of a <see cref="CareerEventKind.Leave"/>; null for every other kind.</summary>
    public DateOnly? EndDate { get; private set; }

    /// <summary>Encrypted at rest.</summary>
    public string Label { get; private set; } = string.Empty;

    /// <summary>In <see cref="Currency"/>; encrypted at rest.</summary>
    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = string.Empty;

    /// <summary>Free text; encrypted at rest. Null when the person wrote none.</summary>
    public string? Note { get; private set; }

    /// <summary>When the person retired the event: kept as history, no longer counted. An edit clears it. Null if never retired.</summary>
    public DateTimeOffset? RetiredAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private CareerEvent() { }

    public static CareerEvent Create(
        Guid userId, CareerEventKind kind, DateOnly date, DateOnly? endDate, string label, decimal amount, string currency, string? note)
    {
        var career = new CareerEvent
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        };
        career.Update(kind, date, endDate, label, amount, currency, note);
        return career;
    }

    public void Update(
        CareerEventKind kind, DateOnly date, DateOnly? endDate, string label, decimal amount, string currency, string? note)
    {
        Kind = kind;
        Date = date;
        EndDate = kind == CareerEventKind.Leave ? endDate : null;
        Label = label.Trim();
        Amount = amount;
        Currency = currency.ToUpperInvariant();
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        RetiredAt = null;
    }

    /// <summary>Keeps the event as history, no longer counted. Retiring twice keeps the first time.</summary>
    public void Retire(DateTimeOffset now) => RetiredAt ??= now;

    /// <summary>
    /// Whether the event still counts on <paramref name="today"/>: not retired, and not already in the
    /// past (counting an event that already happened would count it twice). A leave
    /// under way is the exception: it counts until its end date has passed, for the months still ahead.
    /// </summary>
    public bool IsCounted(DateOnly today) => IsCounted(Kind, Date, EndDate, RetiredAt, today);

    public static bool IsCounted(CareerEventKind kind, DateOnly date, DateOnly? endDate, DateTimeOffset? retiredAt, DateOnly today) =>
        retiredAt is null && (date > today || (kind == CareerEventKind.Leave && endDate > today));
}

/// <summary>The bounds a career event is validated against and stored in.</summary>
public static class CareerEventLimits
{
    public const int LabelMaxLength = 100;
    public const int NoteMaxLength = 500;

    /// <summary>Below the 18,2 money ceiling.</summary>
    public const decimal MaxAmount = 1_000_000_000_000m;

    public const int MaxYearsAhead = 50;
}
