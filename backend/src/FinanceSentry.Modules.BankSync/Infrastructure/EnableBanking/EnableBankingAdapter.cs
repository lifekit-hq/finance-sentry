namespace FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;

using System.Security.Cryptography;
using System.Text;
using FinanceSentry.Core.Domain;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.BankSync.Application.Services;
using FinanceSentry.Modules.BankSync.Application.Services.CategoryMapping;
using FinanceSentry.Modules.BankSync.Domain.Interfaces;

/// <summary>
/// <see cref="IBankProvider"/> for Enable Banking. The credential on every call is the connection's session id.
/// An account's <c>ExternalAccountId</c> comes from its identification hash, not its uid: the uid changes with every
/// session, the hash survives a re-approval, so a renewed consent finds the same stored account and its history.
/// </summary>
public class EnableBankingAdapter(
    IEnableBankingClient client,
    ITransactionCategorizer categorizer,
    IActiveSubscriptionsReader activeSubscriptions) : IBankProvider
{
    public const string Name = "enablebanking";

    /// <summary>The cash account type Enable Banking gives a credit card.</summary>
    public const string CardAccountType = "CARD";

    public const string CardProductType = "card";

    private const int InitialSyncWindowDays = 365;

    /// <summary>
    /// Trailing days re-read on every incremental sync. Booking dates never move, but a late-posted entry can land
    /// behind the watermark; dedup makes the overlap idempotent.
    /// </summary>
    private const int ResyncLookbackDays = 7;

    public string ProviderName => Name;

    public async Task<IReadOnlyList<BankAccountInfo>> GetAccountsAsync(string credential, CancellationToken ct = default)
    {
        var session = await client.GetSessionAsync(credential, ct);
        var result = new List<BankAccountInfo>(session.Accounts.Count);
        foreach (var a in session.Accounts)
            result.Add(await ToInfoAsync(a, ct));
        return result;
    }

    /// <summary>Lists a freshly created session's accounts, which carry the type, name and limit a later read of the session omits.</summary>
    public async Task<IReadOnlyList<BankAccountInfo>> DescribeAsync(EnableBankingSession session, CancellationToken ct = default)
    {
        var result = new List<BankAccountInfo>(session.Accounts.Count);
        foreach (var a in session.Accounts)
            result.Add(await ToInfoAsync(a, ct));
        return result;
    }

    public async Task<(IReadOnlyList<TransactionCandidate> Candidates, DateTime? NextSyncFrom)> SyncTransactionsAsync(
        string credential, string externalAccountId, Guid accountId, Guid userId,
        DateTime? since, CancellationToken ct = default)
    {
        var uid = await ResolveUidAsync(credential, externalAccountId, ct);
        var installmentPlans = await activeSubscriptions.GetActiveInstallmentPlansAsync(userId, ct);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var overlapFrom = today.AddDays(-ResyncLookbackDays);
        var watermarkFrom = since.HasValue ? DateOnly.FromDateTime(since.Value.Date) : today.AddDays(-InitialSyncWindowDays);
        var from = watermarkFrom < overlapFrom ? watermarkFrom : overlapFrom;

        var booked = await client.GetTransactionsAsync(uid, from, ct);
        var candidates = booked.Select(t => Map(t, accountId, userId, installmentPlans)).ToList();
        return (candidates, DateTime.UtcNow);
    }

    public async Task DisconnectAsync(string credential, CancellationToken ct = default)
    {
        await client.DeleteSessionAsync(credential, ct);
    }

    /// <summary>The balance of one account by its stored id: the owed amount of a card, the funds of an account.</summary>
    public async Task<decimal?> GetBalanceAsync(string credential, string externalAccountId, bool isCard, CancellationToken ct = default)
    {
        var uid = await ResolveUidAsync(credential, externalAccountId, ct);
        return PickBalance(await client.GetBalancesAsync(uid, ct), isCard);
    }

    /// <summary>
    /// Revolut sends one interim-available balance for a card, negative while money is owed. The stored credit-account
    /// convention is the owed amount, positive for debt, so a card's balance is negated; an account's balance stays.
    /// </summary>
    internal static decimal? PickBalance(IReadOnlyList<EnableBankingBalance> balances, bool isCard)
    {
        var chosen = balances.FirstOrDefault(b => b.BalanceType == "CLBD")
            ?? balances.FirstOrDefault(b => b.BalanceType == "ITBD")
            ?? balances.FirstOrDefault(b => b.BalanceType == "ITAV")
            ?? balances.FirstOrDefault();
        if (chosen is null)
            return null;
        return isCard ? -chosen.Amount : chosen.Amount;
    }

    private async Task<BankAccountInfo> ToInfoAsync(EnableBankingAccount a, CancellationToken ct)
    {
        var isCard = a.CashAccountType == CardAccountType;
        decimal? balance = null;
        try
        {
            balance = PickBalance(await client.GetBalancesAsync(a.Uid, ct), isCard);
        }
        catch (EnableBankingException)
        {
            // Best-effort: a balance that cannot be read must not stop the account from being listed.
        }

        return new BankAccountInfo(
            ExternalAccountId: ExternalAccountIdOf(a.IdentificationHash),
            Name: string.IsNullOrWhiteSpace(a.Name) ? "Revolut" : a.Name,
            AccountType: isCard ? "credit" : "checking",
            AccountNumberLast4: Last4(a.Iban),
            CurrentBalance: balance,
            Currency: a.Currency,
            OwnerName: string.Empty,
            ProductType: isCard ? CardProductType : null,
            CreditLimit: isCard ? a.CreditLimit : null);
    }

    /// <summary>
    /// The stored id of an account: the lowercase SHA-256 hex of its identification hash, 64 characters. The hash
    /// itself is a base64 field path, a dot and a base64 SHA-256, 97 characters in Enable Banking's own example, so it
    /// does not fit <see cref="FinanceSentry.Modules.BankSync.Domain.BankAccount.ExternalAccountIdMaxLength"/>.
    /// Stored rows are keyed by this value, so the derivation never changes.
    /// </summary>
    private static string ExternalAccountIdOf(string identificationHash) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identificationHash)));

    private async Task<string> ResolveUidAsync(string sessionId, string externalAccountId, CancellationToken ct)
    {
        var session = await client.GetSessionAsync(sessionId, ct);
        return session.Accounts.FirstOrDefault(a => ExternalAccountIdOf(a.IdentificationHash) == externalAccountId)?.Uid
            ?? throw new EnableBankingException(
                "ENABLEBANKING_ACCOUNT_NOT_IN_SESSION", "The account is not part of the stored session.", 404);
    }

    internal const string RepaymentCode = "TRANSFER";

    /// <summary>
    /// A credit the bank codes TRANSFER is the owner paying the card off from another account; the remittance ("To EUR")
    /// says nothing of that, so the bank's code is the provider category the ladder reads. The recategorization backfill
    /// calls this too, so a re-run keeps what ingest decided.
    /// </summary>
    internal static string? ProviderCategoryOf(string? bankTransactionCode, string? transactionType) =>
        bankTransactionCode == RepaymentCode && string.Equals(transactionType, "credit", StringComparison.OrdinalIgnoreCase)
            ? CategoryKeys.TransferIn
            : null;

    private TransactionCandidate Map(
        EnableBankingTransaction t, Guid accountId, Guid userId, IReadOnlyList<ActiveInstallmentPlan> plans)
    {
        var txType = t.IsDebit ? "debit" : "credit";
        var description = string.IsNullOrWhiteSpace(t.Remittance) ? t.CounterpartyName ?? string.Empty : t.Remittance;
        var posted = t.BookingDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var occurred = (t.ValueDate ?? t.BookingDate).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        var category = categorizer.Categorize(
            new CategorizationSignals(
                Description: description,
                MerchantName: t.CounterpartyName,
                TransactionType: txType,
                Amount: t.Amount,
                Mcc: t.MerchantCategoryCode,
                ProviderCategory: ProviderCategoryOf(t.BankTransactionCode, txType)),
            plans) ?? CategoryKeys.Uncategorized;

        return new TransactionCandidate(
            AccountId: accountId,
            UserId: userId,
            Amount: t.Amount,
            TransactionDate: occurred,
            PostedDate: posted,
            Description: description,
            IsPending: false,
            TransactionType: txType,
            MerchantName: t.CounterpartyName,
            MerchantCategory: category,
            Mcc: t.MerchantCategoryCode,
            SourceCategory: t.BankTransactionCode);
    }

    private static string Last4(string? iban) =>
        iban is { Length: >= 4 } && iban[^4..].All(char.IsDigit) ? iban[^4..] : "0000";
}
