namespace FinanceSentry.Tests.Unit.BankSync.Services;

using FinanceSentry.Core.Domain;
using FinanceSentry.Modules.BankSync.Application.Services;
using FinanceSentry.Modules.BankSync.Domain;
using Xunit;

/// <summary>
/// Intent (FIS-26 card-feed): the card's repayments pair with the paying account's debit as transfers, so
/// neither leg counts as spend or income. The card's remittance ("To EUR") shares no wording with the paying
/// account's line, so the provider's TRANSFER code on the card credit confirms the pair.
/// </summary>
public class CardRepaymentTransferTests
{
    private static readonly Guid User = Guid.NewGuid();
    private readonly TransferDetectionService _sut = new();

    private static Transaction Debit(decimal amount, DateTime day, string description = "Revolut Credit Card repayment") => new()
    {
        UserId = User, AccountId = Guid.NewGuid(), Amount = amount, TransactionType = "debit",
        PostedDate = day, TransactionDate = day, Description = description,
    };

    private static Transaction CardCredit(decimal amount, DateTime day, string? sourceCategory = "TRANSFER") => new()
    {
        UserId = User, AccountId = Guid.NewGuid(), Amount = amount, TransactionType = "credit",
        PostedDate = day, TransactionDate = day, Description = "To EUR",
        MerchantCategory = CategoryKeys.TransferIn, SourceCategory = sourceCategory,
    };

    [Fact]
    public void RepaymentCredit_PairsWithTheSameAmountDebitWithinTwoDays()
    {
        var debit = Debit(250m, new DateTime(2026, 12, 20));
        var credit = CardCredit(250m, new DateTime(2026, 12, 21));

        Assert.True(_sut.IsLikelyTransfer(debit, credit));
        Assert.Equal(new HashSet<Guid> { debit.Id, credit.Id }, _sut.DetectTransferTransactionIds([debit, credit]));
    }

    [Fact]
    public void RepaymentCredit_DoesNotPairWithADifferentAmount()
    {
        Assert.False(_sut.IsLikelyTransfer(Debit(251m, new DateTime(2026, 12, 20)), CardCredit(250m, new DateTime(2026, 12, 21))));
    }

    [Fact]
    public void CreditWithoutTheProviderTransferCode_StillNeedsSimilarWording()
    {
        var credit = CardCredit(250m, new DateTime(2026, 12, 21), sourceCategory: "CARD_REFUND");
        credit.MerchantCategory = CategoryKeys.Uncategorized;

        Assert.False(_sut.IsLikelyTransfer(Debit(250m, new DateTime(2026, 12, 20), "Salary March"), credit));
    }
}
