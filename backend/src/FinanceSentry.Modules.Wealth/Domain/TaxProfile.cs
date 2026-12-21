namespace FinanceSentry.Modules.Wealth.Domain;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Domain;
using FinanceSentry.Infrastructure.Auditing;

/// <summary>
/// The tax situation the person stated about themselves (#454), one row per person. Only the account export and purge touch it now; the entity stays mapped until its table is dropped.
/// <see cref="JurisdictionNotes"/> and <see cref="Caveat"/> are field-encrypted (the columns hold ciphertext).
/// </summary>
[AuditedProfileData(ResourceTypeName)]
public sealed class TaxProfile : IHasUpdatedAt, IUserOwned
{
    /// <summary>The resource type the audit trail records for a write of this entity.</summary>
    public const string ResourceTypeName = "tax_profile";

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }

    /// <summary>ISO 3166-1 alpha-2 code, upper case ("IE"); null when the person gave none.</summary>
    public string? Jurisdiction { get; private set; }

    /// <summary>Free text about the jurisdiction's rules as the person understands them; encrypted at rest.</summary>
    public string? JurisdictionNotes { get; private set; }

    /// <summary>Free text the person wants read beside every tax figure; encrypted at rest.</summary>
    public string? Caveat { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private TaxProfile() { }

    public static TaxProfile Create(Guid userId, string? jurisdiction, string? jurisdictionNotes, string? caveat)
    {
        var profile = new TaxProfile
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        };
        profile.Update(jurisdiction, jurisdictionNotes, caveat);
        return profile;
    }

    /// <summary>Restates the profile: an omitted or blank value clears that field (it is not left as it was).</summary>
    public void Update(string? jurisdiction, string? jurisdictionNotes, string? caveat)
    {
        Jurisdiction = Normalize(jurisdiction)?.ToUpperInvariant();
        JurisdictionNotes = Normalize(jurisdictionNotes);
        Caveat = Normalize(caveat);
    }

    private static string? Normalize(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>The bounds a tax profile is validated against and stored in.</summary>
public static class TaxProfileLimits
{
    public const int JurisdictionLength = 2;
    public const int TextMaxLength = 2_000;
}
