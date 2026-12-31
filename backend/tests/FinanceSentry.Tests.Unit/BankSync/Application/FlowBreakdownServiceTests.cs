namespace FinanceSentry.Tests.Unit.BankSync.Application;

using FinanceSentry.Modules.BankSync.Application.Services;
using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Modules.BankSync.Domain.Repositories;
using FluentAssertions;
using Moq;
using Xunit;

/// <summary>
/// Unit tests for FlowBreakdownService (#576): the per-transaction audit view must apply
/// the exact classification MoneyFlowStatisticsService applies, so a bucket's USD sum
/// reproduces the tile it explains.
/// </summary>
public class FlowBreakdownServiceTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private const string Month = "2026-05";
    private static readonly DateTime InMonth = new(2026, 5, 10, 0, 0, 0, DateTimeKind.Utc);

    private static (BankAccount account, Guid accountId) MakeAccount(string currency)
    {
        var a = new BankAccount(UserId, $"item_{Guid.NewGuid():N}", "Bank", "checking", "1234", "Owner", currency, UserId, "truelayer");
        return (a, a.Id);
    }

    private static Transaction MakeTx(
        Guid accountId, decimal amount, string type, DateTime date,
        string description = "desc", string? category = null)
    {
        return new Transaction(accountId, UserId, amount, date, description, Guid.NewGuid().ToString("N"), isPending: false)
        {
            TransactionType = type,
            PostedDate = date,
            IsActive = true,
            MerchantCategory = category
        };
    }

    private static FlowBreakdownService Sut(
        IReadOnlyList<Transaction> transactions,
        BankAccount account,
        CounterpartyClassificationResult classification)
    {
        var txRepo = new Mock<ITransactionRepository>();
        txRepo.Setup(r => r.GetByUserIdSinceAsync(UserId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync(transactions);

        var accountRepo = new Mock<IBankAccountRepository>();
        accountRepo.Setup(r => r.GetByUserIdAsync(UserId, It.IsAny<CancellationToken>()))
                   .ReturnsAsync([account]);

        var counterparty = new Mock<ICounterpartyClassificationService>();
        counterparty.Setup(c => c.ClassifyForWindowAsync(UserId, It.IsAny<int>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(classification);

        return new FlowBreakdownService(
            txRepo.Object, accountRepo.Object, new TransferDetectionService(), counterparty.Object);
    }

    private static CounterpartyClassificationResult WithMatches(params (Guid Id, string Name, string Role)[] matches)
        => new(
            matches.Select(m => m.Id).ToHashSet(),
            [],
            matches.ToDictionary(m => m.Id, m => new CounterpartyMatch(m.Name, m.Role)));

    [Fact]
    public async Task NormalCreditsAndDebits_LandInIncomeAndSpending()
    {
        var (account, accountId) = MakeAccount("USD");
        var salary = MakeTx(accountId, 1000m, "credit", InMonth, "Salary");
        var groceries = MakeTx(accountId, 400m, "debit", InMonth, "Groceries");

        var result = await Sut([salary, groceries], account, CounterpartyResults.None)
            .GetBreakdownAsync(UserId, Month);

        result.Items.Should().HaveCount(2);
        result.Items.Single(i => i.TransactionId == salary.Id).Bucket.Should().Be(FlowBuckets.Income);
        var spend = result.Items.Single(i => i.TransactionId == groceries.Id);
        spend.Bucket.Should().Be(FlowBuckets.Spending);
        spend.Direction.Should().Be("out");
        spend.CounterpartyName.Should().BeNull();
    }

    [Fact]
    public async Task CounterpartyRoles_DecideTheBucket()
    {
        var (account, accountId) = MakeAccount("USD");
        var rent = MakeTx(accountId, 430m, "credit", InMonth, "From Mom");
        var support = MakeTx(accountId, 300m, "debit", InMonth, "To Mom");
        var mortgage = MakeTx(accountId, 315m, "debit", InMonth, "To 400000");
        var invested = MakeTx(accountId, 800m, "debit", InMonth, "To IBKR");
        var withdrawn = MakeTx(accountId, 100m, "credit", InMonth, "From IBKR");

        var classification = WithMatches(
            (rent.Id, "Mom", FlowRoles.FamilySupport),
            (support.Id, "Mom", FlowRoles.FamilySupport),
            (mortgage.Id, "Mortgage", FlowRoles.Household),
            (invested.Id, "Investment routing", FlowRoles.Investment),
            (withdrawn.Id, "Investment routing", FlowRoles.Investment));

        var result = await Sut([rent, support, mortgage, invested, withdrawn], account, classification)
            .GetBreakdownAsync(UserId, Month);

        result.Items.Single(i => i.TransactionId == rent.Id).Bucket.Should().Be(FlowBuckets.Income);
        result.Items.Single(i => i.TransactionId == support.Id).Bucket.Should().Be(FlowBuckets.Spending);
        var mortgageItem = result.Items.Single(i => i.TransactionId == mortgage.Id);
        mortgageItem.Bucket.Should().Be(FlowBuckets.Spending);
        mortgageItem.FlowRole.Should().Be(FlowRoles.Household);
        mortgageItem.CounterpartyName.Should().Be("Mortgage");
        result.Items.Single(i => i.TransactionId == invested.Id).Bucket.Should().Be(FlowBuckets.Invested);
        result.Items.Single(i => i.TransactionId == withdrawn.Id).Bucket.Should().Be(FlowBuckets.InvestmentReturn);
    }

    [Fact]
    public async Task SelfRoutingLegs_LandInExcludedRouting_BothDirections()
    {
        var (account, accountId) = MakeAccount("EUR");
        var outLeg = MakeTx(accountId, 1200m, "debit", InMonth, "Oksana Lysenko");
        var backLeg = MakeTx(accountId, 1200m, "credit", InMonth, "Від: Оксана Лисенко");

        var classification = WithMatches(
            (outLeg.Id, "Routing via mom (EUR)", FlowRoles.SelfRouting),
            (backLeg.Id, "Routing via mom (EUR)", FlowRoles.SelfRouting));

        var result = await Sut([outLeg, backLeg], account, classification)
            .GetBreakdownAsync(UserId, Month);

        result.Items.Should().HaveCount(2);
        result.Items.Should().OnlyContain(i => i.Bucket == FlowBuckets.ExcludedRouting);
        result.Items.Should().OnlyContain(i => i.CounterpartyName == "Routing via mom (EUR)");
    }

    [Fact]
    public async Task TransferCategory_IsExcluded_UnlessACounterpartyClaimedIt()
    {
        var (account, accountId) = MakeAccount("USD");
        var repayment = MakeTx(accountId, 720m, "credit", InMonth, "Card top-up", CategoryKeysTransferIn());
        var claimed = MakeTx(accountId, 315m, "debit", InMonth, "To 400000", "TRANSFER_OUT");

        var classification = WithMatches((claimed.Id, "Mortgage", FlowRoles.Household));

        var result = await Sut([repayment, claimed], account, classification)
            .GetBreakdownAsync(UserId, Month);

        result.Items.Single(i => i.TransactionId == repayment.Id).Bucket.Should().Be(FlowBuckets.ExcludedTransfer);
        result.Items.Single(i => i.TransactionId == claimed.Id).Bucket.Should().Be(FlowBuckets.Spending);
    }

    [Fact]
    public async Task DetectedTransferPair_BothLegsExcluded()
    {
        var (account, accountId) = MakeAccount("USD");
        var (other, otherId) = MakeAccount("USD");

        // Same amount, same day, different accounts, shared description words — the
        // pair-detection confirming signal.
        var debit = MakeTx(accountId, 500m, "debit", InMonth, "internal move alpha");
        var credit = MakeTx(otherId, 500m, "credit", InMonth, "internal move alpha");

        var txRepo = new Mock<ITransactionRepository>();
        txRepo.Setup(r => r.GetByUserIdSinceAsync(UserId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync([debit, credit]);
        var accountRepo = new Mock<IBankAccountRepository>();
        accountRepo.Setup(r => r.GetByUserIdAsync(UserId, It.IsAny<CancellationToken>()))
                   .ReturnsAsync([account, other]);
        var counterparty = new Mock<ICounterpartyClassificationService>();
        counterparty.Setup(c => c.ClassifyForWindowAsync(UserId, It.IsAny<int>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(CounterpartyResults.None);

        var sut = new FlowBreakdownService(
            txRepo.Object, accountRepo.Object, new TransferDetectionService(), counterparty.Object);

        var result = await sut.GetBreakdownAsync(UserId, Month);

        result.Items.Should().HaveCount(2);
        result.Items.Should().OnlyContain(i => i.Bucket == FlowBuckets.ExcludedPair);
    }

    [Fact]
    public async Task OtherMonths_AreFilteredOut_ButStillInformPairDetection()
    {
        var (account, accountId) = MakeAccount("USD");
        var inMay = MakeTx(accountId, 100m, "debit", InMonth, "May spend");
        var inApril = MakeTx(accountId, 999m, "debit", new DateTime(2026, 4, 10, 0, 0, 0, DateTimeKind.Utc), "April spend");

        var result = await Sut([inMay, inApril], account, CounterpartyResults.None)
            .GetBreakdownAsync(UserId, Month);

        result.Month.Should().Be(Month);
        result.Items.Should().ContainSingle(i => i.TransactionId == inMay.Id);
    }

    [Fact]
    public async Task AmountUsd_ConvertsFromTheAccountCurrency()
    {
        var (account, accountId) = MakeAccount("EUR");
        var tx = MakeTx(accountId, 100m, "debit", InMonth, "EUR spend");

        var result = await Sut([tx], account, CounterpartyResults.None)
            .GetBreakdownAsync(UserId, Month);

        var item = result.Items.Single();
        item.Currency.Should().Be("EUR");
        item.Amount.Should().Be(100m);
        // Assert against the converter itself, not a literal — the process-wide rate table
        // may have been swapped by another test.
        item.AmountUsd.Should().Be(FinanceSentry.Core.Utils.CurrencyConverter.ToUsd(100m, "EUR"));
    }

    private static string CategoryKeysTransferIn() => "TRANSFER_IN";

    [Fact]
    public async Task RangeBreakdown_IncludesBothEdgeDaysAndNothingOutsideThem()
    {
        var (account, accountId) = MakeAccount("USD");
        var before = MakeTx(accountId, 1m, "debit", new DateTime(2026, 5, 9, 23, 59, 59, DateTimeKind.Utc));
        var firstDay = MakeTx(accountId, 2m, "debit", new DateTime(2026, 5, 10, 0, 0, 0, DateTimeKind.Utc));
        var lastDay = MakeTx(accountId, 4m, "credit", new DateTime(2026, 5, 12, 23, 59, 59, DateTimeKind.Utc));
        var after = MakeTx(accountId, 8m, "debit", new DateTime(2026, 5, 13, 0, 0, 0, DateTimeKind.Utc));

        var result = await Sut([before, firstDay, lastDay, after], account, CounterpartyResults.None)
            .GetRangeBreakdownAsync(UserId, new DateOnly(2026, 5, 10), new DateOnly(2026, 5, 12));

        result.Items.Select(i => i.TransactionId).Should().BeEquivalentTo([firstDay.Id, lastDay.Id]);
        result.Month.Should().BeEmpty();
        result.From.Should().Be(new DateOnly(2026, 5, 10));
        result.To.Should().Be(new DateOnly(2026, 5, 12));
    }

    [Fact]
    public async Task RangeBreakdown_CrossesAMonthBoundary()
    {
        var (account, accountId) = MakeAccount("USD");
        var april = MakeTx(accountId, 3m, "debit", new DateTime(2026, 4, 30, 12, 0, 0, DateTimeKind.Utc));
        var may = MakeTx(accountId, 5m, "debit", new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc));

        var result = await Sut([april, may], account, CounterpartyResults.None)
            .GetRangeBreakdownAsync(UserId, new DateOnly(2026, 4, 28), new DateOnly(2026, 5, 2));

        result.Items.Should().HaveCount(2);
    }

    private static FlowBreakdownService SutFor(
        IReadOnlyList<Transaction> transactions, params BankAccount[] accounts)
    {
        var txRepo = new Mock<ITransactionRepository>();
        txRepo.Setup(r => r.GetByUserIdSinceAsync(UserId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync(transactions);
        var accountRepo = new Mock<IBankAccountRepository>();
        accountRepo.Setup(r => r.GetByUserIdAsync(UserId, It.IsAny<CancellationToken>()))
                   .ReturnsAsync(accounts);
        var counterparty = new Mock<ICounterpartyClassificationService>();
        counterparty.Setup(c => c.ClassifyForWindowAsync(UserId, It.IsAny<int>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(CounterpartyResults.None);
        return new FlowBreakdownService(
            txRepo.Object, accountRepo.Object, new TransferDetectionService(), counterparty.Object);
    }

    [Fact]
    public async Task SpendingSummary_ScopedToAnAccount_CountsOnlyThatAccountsSpending()
    {
        var (first, firstId) = MakeAccount("USD");
        var (second, secondId) = MakeAccount("USD");
        var onFirst = MakeTx(firstId, 40m, "debit", InMonth, "Coffee");
        var onSecond = MakeTx(secondId, 700m, "debit", InMonth, "Rent");

        var summary = await SutFor([onFirst, onSecond], first, second)
            .GetSpendingSummaryAsync(UserId, firstId, null, null);

        summary.OutflowUsd.Should().Be(40m);
    }

    [Fact]
    public async Task SpendingSummary_ForAllAccounts_SumsInUsdAcrossCurrencies()
    {
        var (usd, usdId) = MakeAccount("USD");
        var (eur, eurId) = MakeAccount("EUR");
        var inUsd = MakeTx(usdId, 100m, "debit", InMonth, "US spend");
        var inEur = MakeTx(eurId, 100m, "debit", InMonth, "EU spend");

        var summary = await SutFor([inUsd, inEur], usd, eur)
            .GetSpendingSummaryAsync(UserId, null, null, null);

        // Against the converter, not a literal: the process-wide rate table may have been swapped.
        summary.OutflowUsd.Should().Be(100m + FinanceSentry.Core.Utils.CurrencyConverter.ToUsd(100m, "EUR"));
    }

    [Fact]
    public async Task SpendingSummary_LeavesOutTransfers_OnTheAccountThatSentThem()
    {
        var (account, accountId) = MakeAccount("USD");
        var (other, otherId) = MakeAccount("USD");
        // A pair-matched move between the user's own accounts, plus a category-marked transfer.
        var sentLeg = MakeTx(accountId, 500m, "debit", InMonth, "internal move alpha");
        var receivedLeg = MakeTx(otherId, 500m, "credit", InMonth, "internal move alpha");
        var markedTransfer = MakeTx(accountId, 90m, "debit", InMonth, "To a friend", "TRANSFER_OUT");
        var groceries = MakeTx(accountId, 25m, "debit", InMonth, "Groceries", "GROCERIES");
        var salary = MakeTx(accountId, 1000m, "credit", InMonth, "Salary");

        var summary = await SutFor([sentLeg, receivedLeg, markedTransfer, groceries, salary], account, other)
            .GetSpendingSummaryAsync(UserId, accountId, null, null);

        summary.OutflowUsd.Should().Be(25m);
        summary.TopCategory.Should().Be("GROCERIES");
        // FIS-153: the ledger marks the account's outgoing rows the outflow leaves out as Not spending;
        // money that came in is never one of them.
        summary.NotSpendingIds.Should().BeEquivalentTo([sentLeg.Id, markedTransfer.Id]);
    }

    [Fact]
    public async Task SpendingSummary_CoversBothEdgeDaysOfTheRange_AndNothingOutsideIt()
    {
        var (account, accountId) = MakeAccount("USD");
        var before = MakeTx(accountId, 1m, "debit", new DateTime(2026, 5, 9, 23, 59, 59, DateTimeKind.Utc));
        var firstDay = MakeTx(accountId, 2m, "debit", new DateTime(2026, 5, 10, 0, 0, 0, DateTimeKind.Utc));
        var lastDay = MakeTx(accountId, 4m, "debit", new DateTime(2026, 5, 12, 23, 59, 59, DateTimeKind.Utc));
        var after = MakeTx(accountId, 8m, "debit", new DateTime(2026, 5, 13, 0, 0, 0, DateTimeKind.Utc));

        var summary = await SutFor([before, firstDay, lastDay, after], account)
            .GetSpendingSummaryAsync(UserId, null, new DateOnly(2026, 5, 10), new DateOnly(2026, 5, 12));

        summary.OutflowUsd.Should().Be(6m);
    }

    [Fact]
    public async Task SpendingSummary_OpenFrom_ReachesTheOldestTransaction()
    {
        var (account, accountId) = MakeAccount("USD");
        var old = MakeTx(accountId, 3m, "debit", new DateTime(2024, 1, 15, 12, 0, 0, DateTimeKind.Utc));
        var recent = MakeTx(accountId, 5m, "debit", DateTime.UtcNow.AddDays(-1));

        var summary = await SutFor([old, recent], account)
            .GetSpendingSummaryAsync(UserId, null, null, null);

        summary.OutflowUsd.Should().Be(8m);
    }

    [Fact]
    public async Task SpendingSummary_TopCategory_IsTheLargestByAmount_NotByCount()
    {
        var (account, accountId) = MakeAccount("USD");
        var txs = new List<Transaction>
        {
            MakeTx(accountId, 5m, "debit", InMonth, "a", "GROCERIES"),
            MakeTx(accountId, 5m, "debit", InMonth, "b", "GROCERIES"),
            MakeTx(accountId, 5m, "debit", InMonth, "c", "GROCERIES"),
            MakeTx(accountId, 400m, "debit", InMonth, "d", "TRAVEL"),
            MakeTx(accountId, 2000m, "credit", InMonth, "salary", "INCOME"),
        };

        var summary = await SutFor(txs, account).GetSpendingSummaryAsync(UserId, null, null, null);

        summary.TopCategory.Should().Be("TRAVEL");
        summary.OutflowUsd.Should().Be(415m);
        summary.Categories.Should().Equal(
            new CategorySpendUsd("TRAVEL", 400m), new CategorySpendUsd("GROCERIES", 15m));
    }

    [Fact]
    public async Task SpendingSummary_WithNoSpending_IsZeroWithoutACategory()
    {
        var (account, accountId) = MakeAccount("USD");
        var salary = MakeTx(accountId, 1000m, "credit", InMonth, "Salary");

        var summary = await SutFor([salary], account).GetSpendingSummaryAsync(UserId, null, null, null);

        summary.OutflowUsd.Should().Be(0m);
        summary.TopCategory.Should().BeNull();
    }

    [Fact]
    public async Task SpendingSummary_NamesAnUncategorizedRow_WithTheUncategorizedKey()
    {
        var (account, accountId) = MakeAccount("USD");
        var tx = MakeTx(accountId, 12m, "debit", InMonth, "Mystery");

        var summary = await SutFor([tx], account).GetSpendingSummaryAsync(UserId, null, null, null);

        summary.TopCategory.Should().Be("UNCATEGORIZED");
    }

    [Fact]
    public async Task UnscopedRange_ReadsTheUnscopedRepositories_ForACallerWithNoPerson()
    {
        // A job has no principal, so the Owner-filtered reads would return nothing: the unscoped entry point must
        // never touch them, and must label the rows exactly as the request path does.
        var (account, accountId) = MakeAccount("USD");
        var groceries = MakeTx(accountId, 400m, "debit", InMonth, "Groceries");
        var salary = MakeTx(accountId, 1000m, "credit", InMonth, "Salary");

        var txRepo = new Mock<ITransactionRepository>(MockBehavior.Strict);
        txRepo.Setup(r => r.GetByUserIdSinceUnscopedAsync(UserId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync([groceries, salary]);
        var accountRepo = new Mock<IBankAccountRepository>(MockBehavior.Strict);
        accountRepo.Setup(r => r.GetByUserIdUnscopedAsync(UserId, It.IsAny<CancellationToken>()))
                   .ReturnsAsync([account]);
        var counterparty = new Mock<ICounterpartyClassificationService>();
        counterparty.Setup(c => c.ClassifyForWindowAsync(UserId, It.IsAny<int>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(CounterpartyResults.None);
        var sut = new FlowBreakdownService(
            txRepo.Object, accountRepo.Object, new TransferDetectionService(), counterparty.Object);

        var result = await sut.GetRangeBreakdownUnscopedAsync(
            UserId, new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31), 12);

        result.Items.Should().HaveCount(2);
        result.Items.Single(i => i.TransactionId == groceries.Id).Bucket.Should().Be(FlowBuckets.Spending);
        result.Items.Single(i => i.TransactionId == salary.Id).Bucket.Should().Be(FlowBuckets.Income);
    }

    [Fact]
    public async Task SpendingSummary_Inflow_IsTheScopesIncomeBucket_WithoutTransfersOrCapitalComingBack()
    {
        var (account, accountId) = MakeAccount("USD");
        var (other, otherId) = MakeAccount("USD");
        var salary = MakeTx(accountId, 1000m, "credit", InMonth, "Salary", "INCOME");
        var refund = MakeTx(accountId, 30m, "credit", InMonth, "Shop refund");
        var markedTransferIn = MakeTx(accountId, 200m, "credit", InMonth, "From savings", "TRANSFER_IN");
        var sentLeg = MakeTx(otherId, 500m, "debit", InMonth, "internal move alpha");
        var receivedLeg = MakeTx(accountId, 500m, "credit", InMonth, "internal move alpha");
        var onOtherAccount = MakeTx(otherId, 70m, "credit", InMonth, "Other salary", "INCOME");
        var outside = MakeTx(accountId, 9m, "credit", new DateTime(2026, 4, 30, 12, 0, 0, DateTimeKind.Utc), "April");

        var summary = await SutFor([salary, refund, markedTransferIn, sentLeg, receivedLeg, onOtherAccount, outside], account, other)
            .GetSpendingSummaryAsync(UserId, accountId, new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31));

        summary.InflowUsd.Should().Be(1030m);
        summary.OutflowUsd.Should().Be(0m);
    }

    [Fact]
    public async Task SpendingSummary_Inflow_EqualsTheIncomeBucketOfTheSameRange()
    {
        var (account, accountId) = MakeAccount("EUR");
        var txs = new List<Transaction>
        {
            MakeTx(accountId, 1200m, "credit", InMonth, "Salary", "INCOME"),
            MakeTx(accountId, 45m, "credit", InMonth, "Refund"),
            MakeTx(accountId, 300m, "debit", InMonth, "Groceries", "FOOD_AND_DRINK"),
            MakeTx(accountId, 80m, "credit", InMonth, "From savings", "TRANSFER_IN"),
        };
        var sut = SutFor(txs, account);
        var from = new DateOnly(2026, 5, 1);
        var to = new DateOnly(2026, 5, 31);

        var summary = await sut.GetSpendingSummaryAsync(UserId, null, from, to);
        var range = await sut.GetRangeBreakdownAsync(UserId, from, to, 120);

        summary.InflowUsd.Should().Be(range.Items.Where(i => i.Bucket == FlowBuckets.Income).Sum(i => i.AmountUsd));
        summary.OutflowUsd.Should().Be(range.Items.Where(i => i.Bucket == FlowBuckets.Spending).Sum(i => i.AmountUsd));
    }

    [Fact]
    public async Task MerchantSpend_SumsTheMerchantsSpendingRows_FromTheDayAcrossAccounts()
    {
        var (first, firstId) = MakeAccount("USD");
        var (second, secondId) = MakeAccount("USD");
        var chosen = MakeTx(firstId, 12m, "debit", InMonth, "TESCO STORES 3297", "FOOD_AND_DRINK");
        var sameStoreElsewhere = MakeTx(secondId, 30m, "debit", InMonth.AddDays(3), "TESCO STORES 4411", "FOOD_AND_DRINK");
        var tooEarly = MakeTx(firstId, 100m, "debit", new DateTime(2026, 4, 30, 12, 0, 0, DateTimeKind.Utc), "TESCO STORES 3297");
        var refund = MakeTx(firstId, 5m, "credit", InMonth, "TESCO STORES 3297");
        var otherMerchant = MakeTx(firstId, 50m, "debit", InMonth, "Lidl");

        var spend = await SutFor([chosen, sameStoreElsewhere, tooEarly, refund, otherMerchant], first, second)
            .GetMerchantSpendAsync(UserId, chosen.Id, new DateOnly(2026, 5, 1));

        spend.Should().Be(new MerchantSpend("out", 42m, 2));
    }

    [Fact]
    public async Task MerchantSpend_ForMoneyIn_SumsWhatTheMerchantPaidIn()
    {
        var (account, accountId) = MakeAccount("USD");
        var may = MakeTx(accountId, 1000m, "credit", InMonth, "ACME LTD PAYROLL", "INCOME");
        var june = MakeTx(accountId, 1100m, "credit", new DateTime(2026, 6, 10, 0, 0, 0, DateTimeKind.Utc), "ACME LTD PAYROLL", "INCOME");
        var paidToThem = MakeTx(accountId, 20m, "debit", InMonth, "ACME LTD PAYROLL");

        var spend = await SutFor([may, june, paidToThem], account)
            .GetMerchantSpendAsync(UserId, june.Id, new DateOnly(2026, 5, 1));

        spend.Should().Be(new MerchantSpend("in", 2100m, 2));
    }

    [Fact]
    public async Task MerchantSpend_LeavesOutRowsTheOutflowLeavesOut()
    {
        var (account, accountId) = MakeAccount("USD");
        var chosen = MakeTx(accountId, 15m, "debit", InMonth, "Revolut top-up");
        var markedTransfer = MakeTx(accountId, 400m, "debit", InMonth, "Revolut top-up", "TRANSFER_OUT");

        var sut = SutFor([chosen, markedTransfer], account);

        (await sut.GetMerchantSpendAsync(UserId, chosen.Id, new DateOnly(2026, 5, 1)))
            .Should().Be(new MerchantSpend("out", 15m, 1));
        (await sut.GetMerchantSpendAsync(UserId, markedTransfer.Id, new DateOnly(2026, 5, 1)))
            .Should().BeNull("a row the outflow does not count has no merchant spend");
    }

    [Fact]
    public async Task MerchantSpend_IsNull_ForARowBeforeTheDay_OrWithNoMerchant()
    {
        var (account, accountId) = MakeAccount("USD");
        var april = MakeTx(accountId, 15m, "debit", new DateTime(2026, 4, 30, 12, 0, 0, DateTimeKind.Utc), "Lidl");
        var unnamed = MakeTx(accountId, 9m, "debit", InMonth, "  ");

        var sut = SutFor([april, unnamed], account);

        (await sut.GetMerchantSpendAsync(UserId, april.Id, new DateOnly(2026, 5, 1))).Should().BeNull();
        (await sut.GetMerchantSpendAsync(UserId, unnamed.Id, new DateOnly(2026, 5, 1))).Should().BeNull();
    }
}
