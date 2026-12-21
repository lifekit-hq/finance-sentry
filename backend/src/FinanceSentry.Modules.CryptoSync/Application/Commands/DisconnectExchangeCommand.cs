using FinanceSentry.Core.Cqrs;
using FinanceSentry.Modules.CryptoSync.Domain.Exceptions;
using FinanceSentry.Modules.CryptoSync.Domain.Repositories;

namespace FinanceSentry.Modules.CryptoSync.Application.Commands;

public sealed record DisconnectExchangeCommand(Guid UserId, string Provider) : ICommand<Unit>;

/// <summary>
/// Disconnects one venue: deactivates its credential and removes its holdings. Another venue's
/// holdings for the same user are never touched.
/// </summary>
public sealed class DisconnectExchangeCommandHandler(
    IExchangeCredentialRepository credentialRepository,
    ICryptoHoldingRepository holdingRepository)
    : ICommandHandler<DisconnectExchangeCommand, Unit>
{
    public async Task<Unit> Handle(DisconnectExchangeCommand command, CancellationToken cancellationToken)
    {
        var credential = await credentialRepository.GetAsync(command.UserId, command.Provider, cancellationToken);
        var holdings = await holdingRepository.GetAllByUserAndProviderAsync(
            command.UserId, command.Provider, cancellationToken);

        var hasActiveCredential = credential is { IsActive: true };
        if (!hasActiveCredential && holdings.Count == 0)
        {
            throw new ExchangeAccountNotFoundException(command.Provider);
        }

        // The credential goes first: a sync that is storing holdings holds it until it commits, so the delete below
        // sees them, and one that asks afterwards stores nothing.
        if (hasActiveCredential)
        {
            credential!.Deactivate();
            credentialRepository.Update(credential);
            await credentialRepository.SaveChangesAsync(cancellationToken);
        }

        await holdingRepository.DeleteByUserAndProviderAsync(command.UserId, command.Provider, cancellationToken);

        return Unit.Value;
    }
}
