using FinanceSentry.Core.Cqrs;
using FinanceSentry.Modules.BrokerageSync.Domain.Exceptions;
using FinanceSentry.Modules.BrokerageSync.Domain.Repositories;

namespace FinanceSentry.Modules.BrokerageSync.Application.Commands;

public sealed record DisconnectIBKRCommand(Guid UserId) : ICommand<Unit>;

public sealed class DisconnectIBKRCommandHandler(
    IIBKRCredentialRepository credentialRepository,
    IBrokerageHoldingRepository holdingRepository)
    : ICommandHandler<DisconnectIBKRCommand, Unit>
{
    private const string IbkrProvider = "ibkr";

    public async Task<Unit> Handle(DisconnectIBKRCommand command, CancellationToken cancellationToken)
    {
        var credential = await credentialRepository.GetByUserIdAsync(command.UserId, cancellationToken);
        var holdings = (await holdingRepository.GetByUserIdAsync(command.UserId, cancellationToken))
            .Where(h => h.Provider == IbkrProvider)
            .ToList();

        var hasActiveCredential = credential is not null && credential.IsActive;
        if (!hasActiveCredential && holdings.Count == 0)
            throw new BrokerAccountNotFoundException(
                $"No active IBKR account found for user {command.UserId}.");

        // The credential goes first: a sync that is storing holdings holds it until it commits, so the delete below
        // sees them, and one that asks afterwards stores nothing.
        if (credential is not null)
        {
            credential.Deactivate();
            credentialRepository.Update(credential);
            await credentialRepository.SaveChangesAsync(cancellationToken);
        }

        await holdingRepository.DeleteByUserIdAndProviderAsync(command.UserId, IbkrProvider, cancellationToken);
        await holdingRepository.SaveChangesAsync(cancellationToken);

        return Unit.Value;
    }
}
