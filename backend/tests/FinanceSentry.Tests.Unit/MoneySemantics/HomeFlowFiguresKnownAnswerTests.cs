namespace FinanceSentry.Tests.Unit.MoneySemantics;

using FinanceSentry.Modules.BankSync.Application.Services;
using FinanceSentry.Modules.BankSync.Application.Services.DetectionPhrases;
using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Modules.BankSync.Domain.Repositories;
using FinanceSentry.Tests.Unit.BankSync.Application;
using FinanceSentry.Tests.Unit.Fx;
using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;

/// <summary>
/// Issue #1626, audit rows 9, 11 and 6 (docs/audits/calculation-audit-2026-12.md): the Home Spent and Income
/// tiles, and the "You saved" line of the net worth bridge, from one fixed set of two accounts and eight
/// transactions. The expected values are worked out by hand from docs/money-semantics.md section 5 on the seed
/// rates (1 UAH = 0.024 USD, 1 EUR = 1.08 USD), never read back from the code under test.
/// <para>
/// The set, with the window starting 20 days before today:
/// </para>
/// <list type="bullet">
/// <item>UAH checking: -6,000 UAH groceries at day -25 (before the window), +100,000 UAH salary at -15, -15,000 UAH rent at -12, -4,500 UAH "Transfer to EUR account" at -10, -2,500 UAH groceries at -3.</item>
/// <item>EUR checking: +100 EUR "Transfer from UAH account" at -10, -50 EUR card hold (pending) at -8, +250 EUR freelance at -2.</item>
/// </list>
/// <para>
/// The 4,500 UAH (108 USD) and 100 EUR (108 USD) legs are one internal transfer and leave both tiles (section 5,
/// "Excluded"); the pending hold counts as spending (section 5, "Included").
/// </para>
/// <list type="bullet">
/// <item>Income in the window: 100,000 UAH = 2,400 USD plus 250 EUR = 270 USD = 2,670 USD.</item>
/// <item>Spending in the window: 15,000 UAH = 360 USD, 2,500 UAH = 60 USD, 50 EUR = 54 USD, in all 474 USD.</item>
/// <item>Saved: 2,670 - 474 = 2,196 USD.</item>
/// <item>The 6,000 UAH (144 USD) before the window stays in the whole-month history: 618 USD of spending.</item>
/// </list>
/// </summary>
public sealed class HomeFlowFiguresKnownAnswerTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly DateTime Today = DateTime.UtcNow.Date;
    private static readonly DateOnly WindowFrom = DateOnly.FromDateTime(Today.AddDays(-20));

    private sealed record Set(
        BankAccount Uah,
        BankAccount Eur,
        List<Transaction> Transactions);

    private static BankAccount Account(string currency) =>
        new(UserId, $"item_{Guid.NewGuid():N}", "Bank", "checking", "1234", "Owner", currency, UserId, "monobank");

    private static Transaction Tx(
        BankAccount account, decimal amount, string type, int daysAgo, string description, bool pending = false)
    {
        var date = Today.AddDays(-daysAgo).AddHours(12);
        return new Transaction(account.Id, UserId, amount, date, description, Guid.NewGuid().ToString("N"), pending)
        {
            TransactionType = type,
            PostedDate = pending ? null : date,
            IsActive = true,
        };
    }

    private static Set FixedSet()
    {
        var uah = Account("UAH");
        var eur = Account("EUR");
        return new Set(uah, eur,
        [
            Tx(uah, 6_000m, "debit", 25, "Silpo groceries"),
            Tx(uah, 100_000m, "credit", 15, "Salary"),
            Tx(uah, 15_000m, "debit", 12, "Rent"),
            Tx(uah, 4_500m, "debit", 10, "Transfer to EUR account"),
            Tx(eur, 100m, "credit", 10, "Transfer from UAH account"),
            Tx(eur, 50m, "debit", 8, "Card hold Lidl", pending: true),
            Tx(uah, 2_500m, "debit", 3, "Silpo groceries"),
            Tx(eur, 250m, "credit", 2, "Freelance invoice"),
        ]);
    }

    private static (Mock<ITransactionRepository> Transactions, Mock<IBankAccountRepository> Accounts) Repositories(Set set)
    {
        var txRepo = new Mock<ITransactionRepository>();
        txRepo.Setup(r => r.GetByUserIdSinceUnscopedAsync(UserId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(set.Transactions);
        txRepo.Setup(r => r.GetByUserIdSinceAsync(UserId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(set.Transactions);
        var accountRepo = new Mock<IBankAccountRepository>();
        accountRepo.Setup(r => r.GetByUserIdUnscopedAsync(UserId, It.IsAny<CancellationToken>())).ReturnsAsync([set.Uah, set.Eur]);
        accountRepo.Setup(r => r.GetByUserIdAsync(UserId, It.IsAny<CancellationToken>())).ReturnsAsync([set.Uah, set.Eur]);
        return (txRepo, accountRepo);
    }

    private static async Task<DashboardData> HomeDataAsync(Set set)
    {
        var (txRepo, accountRepo) = Repositories(set);
        var counterpartyRepo = new Mock<ICounterpartyRepository>();
        counterpartyRepo.Setup(r => r.GetForUserAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var policy = new Mock<ICommittedOutflowPolicy>();
        policy.Setup(p => p.LoadForUserAsync(UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CommittedOutflowRules
            {
                ActiveCommitmentKeys = new HashSet<string>(),
                PinnedMerchantKeys = new HashSet<string>(),
                Phrases = DetectionPhraseSet.Seed,
            });
        var aggregation = new Mock<IAggregationService>();
        aggregation.Setup(s => s.GetAggregatedBalanceAsync(UserId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        aggregation.Setup(s => s.GetAccountCountByTypeAsync(UserId, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var detection = new TransferDetectionService();
        var sut = new DashboardQueryService(
            aggregation.Object,
            new MoneyFlowStatisticsService(txRepo.Object, accountRepo.Object, detection, policy.Object),
            new MerchantCategoryStatisticsService(txRepo.Object, accountRepo.Object, detection),
            new CounterpartyClassificationService(counterpartyRepo.Object, txRepo.Object, accountRepo.Object),
            new Mock<ISyncJobRepository>().Object,
            clock: new FakeTimeProvider(new DateTimeOffset(DateTime.UtcNow)));

        return await sut.GetDashboardDataAsync(UserId, months: 3, windowFrom: WindowFrom);
    }

    [Fact]
    public async Task Home_Spent_Is474Usd_Income_Is2670Usd_OverTheWindow_TheTransferLegsAndThePreWindowGroceriesLeftOut()
    {
        using var _ = FxTableScope.Seed();

        var data = await HomeDataAsync(FixedSet());

        data.WindowFlow!.Sum(f => f.OutflowUsd).Should().Be(474.00m);
        data.WindowFlow!.Sum(f => f.InflowUsd).Should().Be(2_670.00m);
    }

    [Fact]
    public async Task Home_WholeMonthHistory_KeepsThe144UsdGroceriesBeforeTheWindow_SoTheChartsSpendIs618Usd()
    {
        using var _ = FxTableScope.Seed();

        var data = await HomeDataAsync(FixedSet());

        data.MonthlyFlow.Sum(f => f.OutflowUsd).Should().Be(618.00m);
        data.MonthlyFlow.Sum(f => f.InflowUsd).Should().Be(2_670.00m);
    }

    [Fact]
    public async Task Bridge_YouSaved_IsIncomeMinusSpending_2196Usd_TheSameFigureTheTilesShow()
    {
        using var _ = FxTableScope.Seed();
        var set = FixedSet();
        var (txRepo, accountRepo) = Repositories(set);
        var counterparties = new Mock<ICounterpartyClassificationService>();
        counterparties.Setup(c => c.ClassifyForWindowAsync(UserId, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CounterpartyResults.None);
        var breakdown = new FlowBreakdownService(txRepo.Object, accountRepo.Object, new TransferDetectionService(), counterparties.Object);

        var range = await breakdown.GetRangeBreakdownAsync(UserId, WindowFrom, DateOnly.FromDateTime(Today), months: 3);

        var income = range.Items.Where(i => i.Bucket == FlowBuckets.Income).Sum(i => i.AmountUsd);
        var spending = range.Items.Where(i => i.Bucket == FlowBuckets.Spending).Sum(i => i.AmountUsd);
        (income - spending).Should().Be(2_196.00m);
        range.Items.Count(i => i.Bucket == FlowBuckets.ExcludedPair).Should().Be(2, "the 4,500 UAH and 100 EUR legs are one transfer");
    }
}
