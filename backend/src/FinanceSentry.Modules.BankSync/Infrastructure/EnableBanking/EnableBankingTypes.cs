namespace FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;

/// <summary>An account of a session. <see cref="Uid"/> lasts one session; <see cref="IdentificationHash"/> survives a re-approval.</summary>
public record EnableBankingAccount(
    string Uid,
    string IdentificationHash,
    string CashAccountType,
    string Name,
    string Currency,
    string? Iban,
    decimal? CreditLimit);

public record EnableBankingSession(
    string SessionId,
    IReadOnlyList<EnableBankingAccount> Accounts,
    DateTime? ValidUntil);

public record EnableBankingBalance(string BalanceType, decimal Amount, string Currency);

public record EnableBankingTransaction(
    string? EntryReference,
    DateOnly BookingDate,
    DateOnly? ValueDate,
    decimal Amount,
    string Currency,
    bool IsDebit,
    string? CounterpartyName,
    string Remittance,
    string? BankTransactionCode,
    int? MerchantCategoryCode);
