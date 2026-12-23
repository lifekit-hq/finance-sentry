namespace FinanceSentry.Modules.BankSync.Application.Services;

using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Modules.BankSync.Domain.Interfaces;
using FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;

/// <summary>Builds the <see cref="BankAccount"/> row of an Enable Banking account, the one creation path of the connect flow.</summary>
public static class EnableBankingAccountFactory
{
    public static BankAccount Create(EnableBankingConnection connection, BankAccountInfo info) => new(
        userId: connection.UserId,
        externalAccountId: info.ExternalAccountId,
        bankName: connection.ProviderDisplayName,
        accountType: info.AccountType,
        accountNumberLast4: info.AccountNumberLast4,
        ownerName: string.Empty,
        currency: info.Currency,
        createdBy: connection.UserId,
        provider: EnableBankingAdapter.Name)
    {
        EnableBankingConnectionId = connection.Id,
        CurrentBalance = info.CurrentBalance,
        CreditLimit = info.CreditLimit,
        ProductType = info.ProductType,
    };
}
