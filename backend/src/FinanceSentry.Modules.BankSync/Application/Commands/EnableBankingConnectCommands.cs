namespace FinanceSentry.Modules.BankSync.Application.Commands;

using FinanceSentry.Core.Connections;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Infrastructure.Encryption;
using FinanceSentry.Modules.BankSync.Application.Connections;
using FinanceSentry.Modules.BankSync.Application.Services;
using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Modules.BankSync.Domain.Repositories;
using FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

public record BeginEnableBankingConnectCommand(Guid UserId) : ICommand<BeginEnableBankingConnectResult>;

public record BeginEnableBankingConnectResult(string Link, string Reference);

public class BeginEnableBankingConnectCommandHandler(
    IEnableBankingClient client,
    IEnableBankingConnectionRepository connections,
    IOptions<EnableBankingOptions> options,
    TimeProvider time)
    : ICommandHandler<BeginEnableBankingConnectCommand, BeginEnableBankingConnectResult>
{
    /// <summary>One day under the bank's 180-day maximum, so the consent is never refused for its length.</summary>
    public const int RequestedConsentDays = 179;

    public async Task<BeginEnableBankingConnectResult> Handle(
        BeginEnableBankingConnectCommand request, CancellationToken cancellationToken)
    {
        var o = options.Value;
        var reference = Guid.NewGuid().ToString("N");
        var link = await client.StartAuthAsync(
            reference, o.RedirectUri, time.GetUtcNow().UtcDateTime.AddDays(RequestedConsentDays), cancellationToken);

        // A renewal reuses the person's row: the accounts stay attached, and the old session stays in place until the
        // new one is stored, so an abandoned consent does not cut a working connection.
        var providerId = ProviderIdOf(o);
        var existing = await connections.GetByUserAndProviderAsync(request.UserId, providerId, cancellationToken);
        if (existing is not null)
        {
            existing.BeginReauth(reference);
            await connections.UpdateAsync(existing, cancellationToken);
        }
        else
        {
            await connections.AddAsync(
                new EnableBankingConnection(request.UserId, providerId, o.AspspName, reference), cancellationToken);
        }

        return new BeginEnableBankingConnectResult(link, reference);
    }

    public static string ProviderIdOf(EnableBankingOptions o) => $"{o.AspspName}-{o.AspspCountry}".ToLowerInvariant();
}

/// <summary>Finishes the consent <paramref name="UserId"/> started; the state it was started under is <paramref name="Reference"/>.</summary>
public record FinalizeEnableBankingConnectCommand(Guid UserId, string Reference, string Code)
    : ICommand<FinalizeEnableBankingConnectResult>;

public record FinalizeEnableBankingConnectResult(Guid UserId, int AccountsConnected, IReadOnlyList<Guid> CreatedAccountIds);

public class FinalizeEnableBankingConnectCommandHandler(
    IEnableBankingClient client,
    EnableBankingAdapter adapter,
    IEnableBankingConnectionRepository connections,
    ICredentialEncryptionService encryption,
    IBankAccountRepository accounts,
    IScheduledSyncService syncService,
    IBankConnectionHealth connectionHealth,
    TimeProvider time,
    ILogger<FinalizeEnableBankingConnectCommandHandler> logger,
    IEnumerable<ISyncDayRecorder>? syncDays = null)
    : ICommandHandler<FinalizeEnableBankingConnectCommand, FinalizeEnableBankingConnectResult>
{
    public async Task<FinalizeEnableBankingConnectResult> Handle(
        FinalizeEnableBankingConnectCommand request, CancellationToken cancellationToken)
    {
        // Only a consent this person started: one another person began never finishes here, and its code stays unspent.
        var connection = await connections.GetByUserAndReferenceAsync(request.UserId, request.Reference, cancellationToken)
            ?? throw new EnableBankingException(
                "ENABLEBANKING_CONNECTION_NOT_FOUND", "No Enable Banking consent you started matches this approval.", 404);

        if (connection.Status == "LINKED")
            return new FinalizeEnableBankingConnectResult(connection.UserId, connection.BankAccounts.Count, []);

        var session = await client.CreateSessionAsync(request.Code, cancellationToken);
        // Only the card is read here: the consent also lists the current account TrueLayer already reads, and a
        // second copy of it would double its balance in net worth and its spend.
        var infos = (await adapter.DescribeAsync(session, cancellationToken))
            .Where(i => i.ProductType == EnableBankingAdapter.CardProductType)
            .ToList();
        if (infos.Count == 0)
            throw new EnableBankingException(
                "ENABLEBANKING_NO_CARD", "The approval holds no credit card; approve again with the card ticked.", 422);

        var createdIds = new List<Guid>();
        var replacedConnectionIds = new HashSet<Guid>();
        foreach (var info in infos)
        {
            var existing = await accounts.GetByExternalAccountIdUnscopedAsync(info.ExternalAccountId, cancellationToken);
            // The identification hash is the same for anyone who links the same bank account, so only this person's row may move.
            if (existing is not null && existing.UserId != connection.UserId)
                throw new EnableBankingException(
                    "ENABLEBANKING_ACCOUNT_LINKED_ELSEWHERE", "This card is already linked to another person.", 409);
            if (existing is not null)
            {
                if (existing.EnableBankingConnectionId is { } previous && previous != connection.Id)
                    replacedConnectionIds.Add(previous);
                // Before the card moves: the consent it leaves is the one whose expiry warning makes this the warned renewal.
                foreach (var recorder in syncDays ?? [])
                    await recorder.RecordReconnectAsync(
                        existing.UserId, existing.Id, existing.EnableBankingConnectionId, time.GetUtcNow(), cancellationToken);
                existing.MarkReconnectedEnableBanking(connection.Id, info.CurrentBalance ?? existing.CurrentBalance ?? 0m);
                existing.CreditLimit = info.CreditLimit ?? existing.CreditLimit;
                await accounts.UpdateAsync(existing, cancellationToken);
                createdIds.Add(existing.Id);
                continue;
            }

            var account = EnableBankingAccountFactory.Create(connection, info);
            await accounts.AddAsync(account, cancellationToken);
            createdIds.Add(account.Id);
        }

        // Linked only after the accounts exist, so a failure midway never leaves a LINKED connection with none.
        var encrypted = encryption.Encrypt(session.SessionId);
        connection.SetSessionId(encrypted.Ciphertext, encrypted.Iv, encrypted.AuthTag, encrypted.KeyVersion);
        connection.MarkLinked(session.ValidUntil
            ?? time.GetUtcNow().UtcDateTime.AddDays(BeginEnableBankingConnectCommandHandler.RequestedConsentDays));
        await connections.UpdateAsync(connection, cancellationToken);

        await connectionHealth.ResolveReplacedConnectionAlertsAsync(
            connection.UserId, EnableBankingFailureClassifier.ProviderName, replacedConnectionIds, cancellationToken);

        foreach (var createdId in createdIds)
        {
            try
            {
                await syncService.PerformFullSyncAsync(createdId, ct: cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Inline first sync failed for account {CreatedId}; the scheduler will retry.", createdId);
            }
        }

        return new FinalizeEnableBankingConnectResult(connection.UserId, createdIds.Count, createdIds);
    }
}
