using FinanceSentry.Core.Connections;
using FinanceSentry.Modules.BrokerageSync.Application.Services;
using FinanceSentry.Modules.BrokerageSync.Domain;
using FinanceSentry.Modules.BrokerageSync.Domain.Repositories;
using FinanceSentry.Modules.BrokerageSync.Infrastructure.IBKR.Flex;
using FinanceSentry.Modules.BrokerageSync.Infrastructure.IBKR.OAuth;

namespace FinanceSentry.Modules.BrokerageSync.Infrastructure.Connections;

/// <summary>
/// The brokerage module's stored health for the read surfaces (<see cref="IConnectionHealthReader"/>): the person's active
/// IBKR, IBKR Flex and Inzhur credentials. Inzhur is not on the policy's alerts, but its syncs record health.
/// </summary>
public sealed class BrokerageConnectionHealthReader(
    IIBKRCredentialRepository ibkrCredentials,
    IIBKRFlexCredentialRepository flexCredentials,
    IInzhurCredentialRepository inzhurCredentials) : IConnectionHealthReader
{
    public async Task<IReadOnlyList<ConnectionHealthEntry>> GetForUserAsync(Guid userId, CancellationToken ct = default)
    {
        var entries = new List<ConnectionHealthEntry>();
        if (await ibkrCredentials.GetByUserIdUnscopedAsync(userId, ct) is { IsActive: true } ibkr)
        {
            entries.Add(new ConnectionHealthEntry(
                IbkrFailureClassifier.ProviderName, nameof(IBKRCredential), ibkr.Id, ibkr.Health));
        }

        if (await flexCredentials.GetByUserIdUnscopedAsync(userId, ct) is { IsActive: true } flex)
        {
            entries.Add(new ConnectionHealthEntry(
                IbkrFlexFailureClassifier.ProviderName, nameof(IBKRFlexCredential), flex.Id, flex.Health));
        }

        if (await inzhurCredentials.GetByUserIdUnscopedAsync(userId, ct) is { } inzhur)
        {
            entries.Add(new ConnectionHealthEntry(
                InzhurHoldingsMapper.Provider, nameof(InzhurCredential), inzhur.Id, inzhur.Health));
        }

        return entries;
    }
}
