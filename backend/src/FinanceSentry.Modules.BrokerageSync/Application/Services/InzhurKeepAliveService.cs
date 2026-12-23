using FinanceSentry.Infrastructure.Encryption;
using FinanceSentry.Modules.BrokerageSync.Domain;
using FinanceSentry.Modules.BrokerageSync.Domain.Repositories;
using FinanceSentry.Modules.BrokerageSync.Infrastructure.Inzhur;
using Microsoft.Extensions.Logging;

namespace FinanceSentry.Modules.BrokerageSync.Application.Services;

public enum InzhurKeepAliveOutcome
{
    /// <summary>The session was refreshed and the rotated jar stored.</summary>
    Refreshed,

    /// <summary>No active connection with a session to use; nothing was called.</summary>
    Skipped,
}

public interface IInzhurKeepAliveService
{
    /// <summary>
    /// One refresh of the user's cabinet session, stored; nothing is read. A refresh is not a sign-in: it is the same
    /// call the cabinet makes for its own tab, it sends no SMS and it spends nothing of any sign-in allowance. Throws
    /// <see cref="InzhurApiException"/> when Inzhur fails, and leaves the connection active with its session for the next
    /// run: a refused refresh only records its error, because one refusal is not yet a dead session
    /// (<see cref="EndSessionAsync"/>), and a busy or unreachable Inzhur changes nothing.
    /// </summary>
    Task<InzhurKeepAliveOutcome> KeepAliveAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// The connection-health policy confirmed the session is dead (a later refresh was refused too): flips the
    /// connection to <see cref="InzhurConnectionStatus.ReauthRequired"/> and drops the session, within the user's turn,
    /// so only the owner's reconnect revives it. A connection that is no longer active is left alone.
    /// </summary>
    Task EndSessionAsync(Guid userId, string reason, CancellationToken ct = default);
}

public sealed class InzhurKeepAliveService(
    IInzhurCredentialRepository credentialRepository,
    IInzhurApiClient api,
    IInzhurSessionGate gate,
    ICredentialEncryptionService encryption,
    TimeProvider clock,
    ILogger<InzhurKeepAliveService> logger) : IInzhurKeepAliveService
{
    public async Task<InzhurKeepAliveOutcome> KeepAliveAsync(Guid userId, CancellationToken ct = default)
    {
        // Read the jar only once the turn is ours: whoever held it before may have rotated the refresh token.
        using var turn = await gate.EnterAsync(userId, ct);

        var credential = await credentialRepository.GetFreshByUserIdUnscopedAsync(userId, ct);
        if (credential is null || credential.Status != InzhurConnectionStatus.Active || !credential.HasSession)
            return InzhurKeepAliveOutcome.Skipped;

        try
        {
            var session = InzhurSession.Deserialize(encryption.Decrypt(
                credential.EncryptedSession, credential.SessionIv, credential.SessionAuthTag, credential.SessionKeyVersion));

            var refreshed = await api.RefreshAsync(session, ct);
            var idle = IdleFor(credential);
            credential.RefreshSession(Encrypt(refreshed.Serialize()), Now);
            await credentialRepository.SaveChangesAsync(ct);

            logger.LogInformation(
                "Inzhur session for user {UserId} kept alive after {IdleFor}; session started {SessionStartedAt:o}",
                userId, idle, credential.SessionStartedAt);
            return InzhurKeepAliveOutcome.Refreshed;
        }
        catch (InzhurApiException ex) when (ex.Kind == InzhurFailureKind.ReauthRequired)
        {
            // How long this session lived and how long it sat unrefreshed is what the lifetime floor is tuned from.
            logger.LogWarning(
                "Inzhur refused the session refresh for user {UserId} during keep-alive: started {SessionStartedAt:o}, last refreshed {SessionRefreshedAt:o} ({IdleFor} ago)",
                userId, credential.SessionStartedAt, credential.SessionRefreshedAt, IdleFor(credential));
            credential.RecordSyncError(ex.Message);
            await credentialRepository.SaveChangesAsync(ct);
            throw;
        }
    }

    public async Task EndSessionAsync(Guid userId, string reason, CancellationToken ct = default)
    {
        // Within the turn, so a refresh or a reconnect of this user never interleaves with the jar being dropped.
        using var turn = await gate.EnterAsync(userId, ct);

        var credential = await credentialRepository.GetFreshByUserIdUnscopedAsync(userId, ct);
        if (credential is null || credential.Status != InzhurConnectionStatus.Active)
            return;

        logger.LogWarning(
            "Inzhur session for user {UserId} refused again: started {SessionStartedAt:o}, last refreshed {SessionRefreshedAt:o}; reconnect needed",
            userId, credential.SessionStartedAt, credential.SessionRefreshedAt);
        credential.MarkReauthRequired(reason);
        await credentialRepository.SaveChangesAsync(ct);
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private TimeSpan? IdleFor(InzhurCredential credential)
        => credential.SessionRefreshedAt is { } last ? Now - last : null;

    private EncryptedSecret Encrypt(string plaintext)
    {
        var result = encryption.Encrypt(plaintext);
        return new EncryptedSecret(result.Ciphertext, result.Iv, result.AuthTag, result.KeyVersion);
    }
}
