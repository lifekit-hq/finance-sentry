namespace FinanceSentry.Modules.BankSync.Domain;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Connections;
using FinanceSentry.Core.Domain;

/// <summary>One Enable Banking consent: a session the person approved at their bank, holding the accounts it lists.</summary>
public class EnableBankingConnection : Entity, IHasUpdatedAt, IUserOwned
{
    public Guid UserId { get; private set; }
    public string ProviderId { get; private set; } = string.Empty;
    public string ProviderDisplayName { get; private set; } = string.Empty;
    public string Reference { get; private set; } = string.Empty;
    public string Status { get; set; } = "CREATED";

    public byte[] EncryptedSessionId { get; private set; } = [];
    public byte[] Iv { get; private set; } = [];
    public byte[] AuthTag { get; private set; } = [];
    public int KeyVersion { get; private set; } = 1;

    public DateTime? ConnectionExpiresAt { get; set; }
    public DateTime? LastSyncAt { get; set; }

    public ICollection<BankAccount> BankAccounts { get; set; } = [];

    public EnableBankingConnection() { }

    public EnableBankingConnection(
        Guid userId,
        string providerId,
        string providerDisplayName,
        string reference)
    {
        if (string.IsNullOrWhiteSpace(providerId))
            throw new ArgumentException("ProviderId cannot be empty.", nameof(providerId));
        if (string.IsNullOrWhiteSpace(reference))
            throw new ArgumentException("Reference cannot be empty.", nameof(reference));

        UserId = userId;
        ProviderId = providerId;
        ProviderDisplayName = providerDisplayName;
        Reference = reference;
    }

    /// <summary>Stores the session id encrypted under <paramref name="keyVersion"/>, the version the ciphertext was produced under.</summary>
    public void SetSessionId(byte[] ciphertext, byte[] iv, byte[] authTag, int keyVersion)
    {
        EncryptedSessionId = ciphertext;
        Iv = iv;
        AuthTag = authTag;
        KeyVersion = keyVersion;
    }

    public void MarkLinked(DateTime? expiresAt)
    {
        Status = "LINKED";
        ConnectionExpiresAt = expiresAt;
    }

    public void MarkExpired()
    {
        Status = "EXPIRED";
    }

    /// <summary>Reuses this row for a re-approval: a fresh state, back to CREATED, accounts kept, the old session left in place until the new one is stored.</summary>
    public void BeginReauth(string newReference)
    {
        if (string.IsNullOrWhiteSpace(newReference))
            throw new ArgumentException("Reference cannot be empty.", nameof(newReference));

        Reference = newReference;
        Status = "CREATED";
    }

    /// <summary>Re-encrypts the same session id under a newer key; payload and key version move together.</summary>
    public void RotateEncryption(byte[] ciphertext, byte[] iv, byte[] authTag, int keyVersion)
    {
        EncryptedSessionId = ciphertext;
        Iv = iv;
        AuthTag = authTag;
        KeyVersion = keyVersion;
    }

    /// <summary>
    /// Health of this consent by the connection-health policy, recorded on each of its accounts' syncs and on
    /// discovery's listing; it drives the connection's sync-failure alert (<c>BankConnectionHealth</c>, Option B, S2).
    /// </summary>
    public ConnectionHealth Health { get; private set; } = new();

    public void ApplyHealth(ConnectionHealth health) => Health = health;
}
