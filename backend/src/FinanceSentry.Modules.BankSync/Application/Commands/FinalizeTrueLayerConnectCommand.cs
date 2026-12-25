namespace FinanceSentry.Modules.BankSync.Application.Commands;

using FinanceSentry.Core.Connections;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Infrastructure.Encryption;
using FinanceSentry.Modules.BankSync.Application.Connections;
using FinanceSentry.Modules.BankSync.Application.Services;
using FinanceSentry.Modules.BankSync.Domain.Repositories;
using FinanceSentry.Modules.BankSync.Infrastructure.TrueLayer;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

/// <summary>Finishes the connect flow <paramref name="UserId"/> started; the state it was started under is <paramref name="Reference"/>.</summary>
public record FinalizeTrueLayerConnectCommand(Guid UserId, string Reference, string Code) : ICommand<FinalizeTrueLayerConnectResult>;

public record FinalizeTrueLayerConnectResult(
    Guid UserId,
    int AccountsConnected,
    IReadOnlyList<Guid> CreatedAccountIds);

public class FinalizeTrueLayerConnectCommandHandler(
    ITrueLayerClient client,
    ITrueLayerConnectionRepository connections,
    ICredentialEncryptionService encryption,
    IBankAccountRepository accounts,
    IScheduledSyncService syncService,
    IBankConnectionHealth connectionHealth,
    IOptions<TrueLayerOptions> options,
    ILogger<FinalizeTrueLayerConnectCommandHandler> logger,
    IEnumerable<ISyncDayRecorder>? syncDays = null,
    TimeProvider? time = null)
    : ICommandHandler<FinalizeTrueLayerConnectCommand, FinalizeTrueLayerConnectResult>
{
    public async Task<FinalizeTrueLayerConnectResult> Handle(
        FinalizeTrueLayerConnectCommand request, CancellationToken cancellationToken)
    {
        // Only a flow this person started: a consent another person began never finishes here, and its code stays unspent.
        var connection = await connections.GetByUserAndReferenceAsync(request.UserId, request.Reference, cancellationToken)
            ?? throw new TrueLayerException(
                "TRUELAYER_CONNECTION_NOT_FOUND",
                "No TrueLayer connect flow you started matches this approval.",
                404);

        if (connection.Status == "LINKED")
            return new FinalizeTrueLayerConnectResult(connection.UserId, connection.BankAccounts.Count, []);

        var redirectUri = options.Value.RedirectUri;

        var tokens = await client.ExchangeCodeAsync(request.Code, redirectUri, cancellationToken);
        if (string.IsNullOrEmpty(tokens.RefreshToken))
            throw new TrueLayerException(
                "TRUELAYER_NO_REFRESH_TOKEN",
                "Bank returned no refresh token. Ensure offline_access scope is requested.",
                400);

        var providerAccounts = await client.ListAccountsAsync(tokens.AccessToken, cancellationToken);
        var createdIds = new List<Guid>();
        var replacedConnectionIds = new HashSet<Guid>();

        foreach (var pa in providerAccounts)
        {
            decimal? currentBalance = null;
            try
            {
                var bal = await client.GetBalanceAsync(tokens.AccessToken, pa.AccountId, cancellationToken);
                currentBalance = bal?.Current;
            }
            catch (TrueLayerException)
            {
                // Best-effort: skip balance, account is still usable.
            }

            var existing = await accounts.GetByExternalAccountIdUnscopedAsync(pa.AccountId, cancellationToken);
            if (existing != null)
            {
                // Reconnect/reauth: heal the existing account in place instead of skipping it.
                // Re-point it at the freshly linked connection and clear reauth_required so the
                // scheduler resumes syncing. A follow-up sync is enqueued below to backfill data.
                NoteReplacedConnection(existing, connection.Id, replacedConnectionIds);
                await RecordReconnectAsync(existing, cancellationToken);
                existing.MarkReconnected(connection.Id, currentBalance ?? existing.CurrentBalance ?? 0m);
                await accounts.UpdateAsync(existing, cancellationToken);
                createdIds.Add(existing.Id);
                continue;
            }

            var account = TrueLayerAccountFactory.CreateAccount(connection, pa, currentBalance);

            await accounts.AddAsync(account, cancellationToken);
            createdIds.Add(account.Id);
        }

        // Credit cards live behind /data/v1/cards, not /data/v1/accounts — without this pass
        // a Revolut/AIB credit card is invisible to the whole system. Card support is
        // provider-dependent, so a failing /cards call means "no cards", not a failed connect.
        IReadOnlyList<TrueLayerAccountInfo> providerCards = [];
        try
        {
            providerCards = await client.ListCardsAsync(tokens.AccessToken, cancellationToken);
        }
        catch (TrueLayerException ex)
        {
            logger.LogInformation(
                "TrueLayer /cards unavailable for connection {ConnectionId}: {Error}",
                connection.Id, ex.Message);
        }

        foreach (var card in providerCards)
        {
            decimal? owed = null;
            decimal? creditLimit = null;
            try
            {
                var bal = await client.GetCardBalanceAsync(tokens.AccessToken, card.AccountId, cancellationToken);
                owed = bal?.Current;
                creditLimit = bal?.CreditLimit;
            }
            catch (TrueLayerException)
            {
                // Best-effort: skip balance, card is still usable.
            }

            var existing = await accounts.GetByExternalAccountIdUnscopedAsync(card.AccountId, cancellationToken);
            if (existing != null)
            {
                NoteReplacedConnection(existing, connection.Id, replacedConnectionIds);
                await RecordReconnectAsync(existing, cancellationToken);
                existing.MarkReconnected(connection.Id, owed ?? existing.CurrentBalance ?? 0m);
                existing.CreditLimit = creditLimit ?? existing.CreditLimit;
                await accounts.UpdateAsync(existing, cancellationToken);
                createdIds.Add(existing.Id);
                continue;
            }

            var cardAccount = TrueLayerAccountFactory.CreateCardAccount(connection, card, owed, creditLimit);

            await accounts.AddAsync(cardAccount, cancellationToken);
            createdIds.Add(cardAccount.Id);
        }

        // Persist the linked connection only after its accounts/cards exist — marking LINKED
        // earlier left the connection stuck LINKED with zero accounts whenever account creation
        // failed partway through (issue #473).
        var encrypted = encryption.Encrypt(tokens.RefreshToken);
        connection.SetRefreshToken(encrypted.Ciphertext, encrypted.Iv, encrypted.AuthTag, encrypted.KeyVersion);
        connection.MarkLinked(expiresAt: DateTime.UtcNow.AddDays(90));
        await connections.UpdateAsync(connection, cancellationToken);

        // Accounts moved off an earlier connection of this user: its connection-keyed "reconnect" alert would otherwise
        // stay open for good, because no sync ever runs against that connection again.
        await connectionHealth.ResolveReplacedConnectionAlertsAsync(
            connection.UserId, TrueLayerFailureClassifier.ProviderName, replacedConnectionIds, cancellationToken);

        // Sync inline with the freshly-exchanged access token while its SCA session is still
        // active — this is the only window in which strict banks (e.g. AIB) will return
        // transaction history; a deferred background job would refresh the token and lose SCA.
        // Failures here don't fail the reconnect: the connection is already linked and the
        // recurring scheduler will retry (balance-only for SCA-locked providers).
        foreach (var accountId in createdIds)
        {
            try
            {
                await syncService.PerformFullSyncAsync(
                    accountId, ct: cancellationToken,
                    preAcquiredTrueLayerAccessToken: tokens.AccessToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex,
                    "Inline reconnect sync failed for account {AccountId}; scheduler will retry.",
                    accountId);
            }
        }

        return new FinalizeTrueLayerConnectResult(
            UserId: connection.UserId,
            AccountsConnected: createdIds.Count,
            CreatedAccountIds: createdIds);
    }

    // Before the account moves: the consent it leaves is the one whose expiry warning makes this the warned re-consent.
    private async Task RecordReconnectAsync(Domain.BankAccount account, CancellationToken ct)
    {
        var at = (time ?? TimeProvider.System).GetUtcNow();
        foreach (var recorder in syncDays ?? [])
            await recorder.RecordReconnectAsync(account.UserId, account.Id, account.TrueLayerConnectionId, at, ct);
    }

    private static void NoteReplacedConnection(Domain.BankAccount account, Guid newConnectionId, HashSet<Guid> replaced)
    {
        if (account.TrueLayerConnectionId is { } previous && previous != newConnectionId)
            replaced.Add(previous);
    }
}
