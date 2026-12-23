namespace FinanceSentry.Tests.Unit.BankSync.Application;

using FinanceSentry.Core.Api;
using FinanceSentry.Core.Domain;
using FinanceSentry.Modules.BankSync.Application.Queries;
using FinanceSentry.Modules.BankSync.Application.Services;
using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Modules.BankSync.Infrastructure.Persistence;
using FinanceSentry.Modules.BankSync.Infrastructure.Persistence.Repositories;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

/// <summary>
/// The ledger's category filter (<c>category=KEY</c> on the transaction list) resolves the computed
/// <c>FAMILY_SUPPORT</c> bucket (never stored on a row) to the outbound counterparty legs it counted, and
/// <c>UNCATEGORIZED</c> to rows with a null category column as well as the stored key. Both sides run over
/// the real repositories and services against one in-memory book.
/// </summary>
public class TopCategoryDrillDownTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private sealed record Book(BankSyncDbContext Context, Guid FamilyDebitId);

    private static async Task<Book> SeedAsync(Action<BankSyncDbContext, BankAccount>? extra = null)
    {
        var context = new BankSyncDbContext(
            new DbContextOptionsBuilder<BankSyncDbContext>()
                .UseInMemoryDatabase($"ledger-category-{Guid.NewGuid():N}").Options,
            new FixedCurrentUser(UserId));

        var uah = Account("Monobank", "UAH");
        var eur = Account("Revolut", "EUR");
        var usd = Account("Interactive Brokers", "USD");

        var mom = new Counterparty { UserId = UserId, Name = "Mom", FlowRole = FlowRoles.FamilySupport };
        mom.Rules.Add(new CounterpartyRule { CounterpartyId = mom.Id, MatchType = "description_contains", Pattern = "To Mom" });
        mom.Rules.Add(new CounterpartyRule { CounterpartyId = mom.Id, MatchType = "description_contains", Pattern = "From Mom" });

        var familyDebit = Tx(uah, 2000m, "debit", "To Mom card transfer", CategoryKeys.TransferOut);
        var deleted = Tx(eur, 90m, "debit", "Duplicate dinner", "FOOD_AND_DRINK");
        deleted.SoftDelete();

        context.BankAccounts.AddRange(uah, eur, usd);
        context.Counterparties.Add(mom);
        context.Transactions.AddRange(
            Tx(uah, 500m, "debit", "Silpo", "FOOD_AND_DRINK"),
            Tx(eur, 20m, "debit", "Dinner", "FOOD_AND_DRINK"),
            Tx(eur, 5m, "credit", "Dinner refund", "FOOD_AND_DRINK"),
            Tx(uah, 300m, "debit", "Card payment without a category", category: null),
            Tx(usd, 7m, "debit", "IBKR market data fee", CategoryKeys.Uncategorized),
            Tx(eur, 40m, "debit", "Bolt", "TRANSPORTATION"),
            familyDebit,
            Tx(uah, 1000m, "credit", "From Mom rent", CategoryKeys.TransferIn),
            Tx(uah, 800m, "debit", "Top-up to own card", CategoryKeys.TransferOut),
            deleted);
        extra?.Invoke(context, uah);
        await context.SaveChangesAsync();

        return new Book(context, familyDebit.Id);
    }

    [Fact]
    public async Task FamilySupport_ResolvesToTheOutboundCounterpartyLegs()
    {
        var book = await SeedAsync();
        var transactions = new TransactionRepository(book.Context);
        var accounts = new BankAccountRepository(book.Context);
        var ledger = new GetAllTransactionsQueryHandler(
            transactions, accounts,
            new CounterpartyClassificationService(new CounterpartyRepository(book.Context), transactions, accounts));

        var page = await ledger.Handle(
            new GetAllTransactionsQuery(UserId, new PagedRequest(), Categories: [CategoryKeys.FamilySupport]),
            CancellationToken.None);

        page.Transactions.Select(t => t.TransactionId).Should().Equal(book.FamilyDebitId);
    }

    [Fact]
    public async Task Uncategorized_MatchesANullCategoryColumn()
    {
        var book = await SeedAsync();
        var transactions = new TransactionRepository(book.Context);
        var accounts = new BankAccountRepository(book.Context);
        var ledger = new GetAllTransactionsQueryHandler(
            transactions, accounts,
            new CounterpartyClassificationService(new CounterpartyRepository(book.Context), transactions, accounts));

        var page = await ledger.Handle(
            new GetAllTransactionsQuery(UserId, new PagedRequest(), Categories: [CategoryKeys.Uncategorized]),
            CancellationToken.None);

        page.Transactions.Select(t => t.Description).Should().BeEquivalentTo(
            ["Card payment without a category", "IBKR market data fee"]);
    }

    private static BankAccount Account(string bankName, string currency) =>
        new(UserId, $"ext-{Guid.NewGuid():N}", bankName, "checking", "1234", "Owner", currency, UserId, "test-provider");

    private static Transaction Tx(BankAccount account, decimal amount, string type, string description, string? category) =>
        new(account.Id, UserId, amount, DateTime.UtcNow.AddHours(-1), description, $"hash-{Guid.NewGuid():N}")
        {
            TransactionType = type,
            MerchantCategory = category,
        };
}
