namespace FinanceSentry.Modules.BankSync.Application.Services;

using FinanceSentry.Core.Domain;
using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Modules.BankSync.Domain.Repositories;

/// <summary>
/// The bucket a transaction landed in for the month's flow figures. These are the audit
/// labels behind the dashboard tiles: summing <see cref="FlowBreakdownItem.AmountUsd"/> over
/// a bucket reproduces the tile — income over <see cref="Income"/>, outflow over
/// <see cref="Spending"/>, invested over <see cref="Invested"/> — and the excluded buckets
/// show what the math deliberately ignored.
/// </summary>
public static class FlowBuckets
{
    /// <summary>Counts into inflow: a normal credit, or a non-investment counterparty credit.</summary>
    public const string Income = "income";

    /// <summary>Counts into outflow: a normal debit, or a non-investment counterparty debit.</summary>
    public const string Spending = "spending";

    /// <summary>Investment-routing debit: money changing sleeve, reported as invested, never outflow.</summary>
    public const string Invested = "invested";

    /// <summary>Investment-routing credit: capital coming back, not income.</summary>
    public const string InvestmentReturn = "investment-return";

    /// <summary>One leg of a detected debit↔credit pair between the user's own accounts.</summary>
    public const string ExcludedPair = "excluded-pair";

    /// <summary>A self-routing counterparty leg: the user's own money mid-hop, both directions excluded.</summary>
    public const string ExcludedRouting = "excluded-routing";

    /// <summary>Carries a TRANSFER_IN/TRANSFER_OUT category and matched nothing else.</summary>
    public const string ExcludedTransfer = "excluded-transfer";
}

/// <summary>One transaction with the classification the flow statistics applied to it.</summary>
public record FlowBreakdownItem(
    Guid TransactionId,
    Guid AccountId,
    string BankName,
    string AccountLast4,
    string Currency,
    decimal Amount,
    decimal AmountUsd,
    DateTime Date,
    string Description,
    string? MerchantName,
    string? Category,
    string Direction,
    string Bucket,
    string? CounterpartyName,
    string? FlowRole,
    int? Mcc = null);

/// <summary>
/// A month's — or, for the dashboard's day-level windows, a date range's — transactions, each
/// labelled with the bucket it landed in. <see cref="Month"/> is empty for a range, which
/// echoes its UTC calendar days in <see cref="From"/> / <see cref="To"/> instead.
/// </summary>
public record FlowBreakdown(
    string Month,
    IReadOnlyList<FlowBreakdownItem> Items,
    DateOnly? From = null,
    DateOnly? To = null);

/// <summary>
/// The outflow (USD) of one scope (an optional account over an optional day range) and the
/// category that took the most of it. Both come from the <see cref="FlowBuckets.Spending"/>
/// bucket, so transfers and investment routing are outside them exactly as in the dashboard.
/// <see cref="NotSpendingIds"/> are the scope's debits that bucket left out (own-account pairs,
/// marked transfers, self-routing and investing), so a list of the same scope can say which
/// outgoing rows the outflow does not count. <see cref="InflowUsd"/> is the same scope's
/// <see cref="FlowBuckets.Income"/> bucket, the money in the dashboard's income tile counts.
/// </summary>
public record SpendingSummary(
    decimal OutflowUsd,
    string? TopCategory,
    IReadOnlyList<CategorySpendUsd> Categories,
    IReadOnlyList<Guid> NotSpendingIds,
    decimal InflowUsd);

/// <summary>
/// What one merchant took (<see cref="FlowBuckets.Spending"/>) or paid in (<see cref="FlowBuckets.Income"/>) from a
/// day onwards, across every account: the bucket a chosen transaction landed in, narrowed to the rows sharing its
/// merchant key (<see cref="MerchantNameNormalizer.NormalizeDetectionKey"/>). <see cref="Count"/> includes the chosen
/// row.
/// </summary>
public record MerchantSpend(string Direction, decimal AmountUsd, int Count);

/// <summary>One category's share of a <see cref="SpendingSummary"/>, in USD.</summary>
public record CategorySpendUsd(string Category, decimal AmountUsd);

/// <summary>
/// Explains a month of the money-flow statistics transaction by transaction.
/// </summary>
public interface IFlowBreakdownService
{
    /// <summary>
    /// Returns every credit/debit of <paramref name="month"/> labelled with the bucket the
    /// flow statistics put it in. <paramref name="months"/> is the statistics window the
    /// dashboard was rendered with: classification and transfer-pair detection run over that
    /// whole window (a pair can straddle a month boundary), exactly as
    /// <see cref="IMoneyFlowStatisticsService"/> runs them, and the result is then filtered
    /// to the requested month — so the labels here are the tiles' own arithmetic, not a
    /// reimplementation that can drift.
    /// </summary>
    Task<FlowBreakdown> GetBreakdownAsync(
        Guid userId,
        string month,
        int months = 6,
        CancellationToken ct = default);

    /// <summary>
    /// The day-level form of <see cref="GetBreakdownAsync"/>: every credit/debit dated from
    /// <paramref name="from"/> through <paramref name="to"/> (UTC calendar days, both
    /// inclusive), labelled exactly as the dashboard's windowed tiles labelled them. The
    /// classification and pair detection still run over the whole
    /// <paramref name="months"/> window, so a pair straddling the range's edge is paired the
    /// same way. The range is held inside that window's loaded days.
    /// </summary>
    Task<FlowBreakdown> GetRangeBreakdownAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        int months = 6,
        CancellationToken ct = default);

    /// <summary>
    /// <see cref="GetRangeBreakdownAsync"/> for a caller with no person in scope (a job): it reads the user's
    /// accounts and transactions with the Owner filter opted out and keeps its own <c>UserId</c> predicate, and
    /// classifies exactly as the request path does.
    /// </summary>
    Task<FlowBreakdown> GetRangeBreakdownUnscopedAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        int months = 6,
        CancellationToken ct = default);

    /// <summary>
    /// The spending of <paramref name="accountId"/> (every account when null) from
    /// <paramref name="from"/> through <paramref name="to"/> (UTC calendar days, inclusive; an
    /// open end reaches the first day ever / today). Classification and pair detection run over
    /// the longest dashboard history, as in <see cref="GetRangeBreakdownAsync"/>, so a transfer
    /// pair is excluded whichever account the figure is scoped to.
    /// </summary>
    Task<SpendingSummary> GetSpendingSummaryAsync(
        Guid userId,
        Guid? accountId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default);

    /// <summary>
    /// The spend at the merchant of <paramref name="transactionId"/> from <paramref name="from"/> through today (UTC
    /// calendar days, every account), classified over the same history as <see cref="GetSpendingSummaryAsync"/>, so a
    /// row this counts is one the ledger's outflow or income counts too. Null when the row is not in that range, is
    /// in neither bucket (a transfer, routing or investing), or names no merchant.
    /// </summary>
    Task<MerchantSpend?> GetMerchantSpendAsync(
        Guid userId,
        Guid transactionId,
        DateOnly from,
        CancellationToken ct = default);
}

/// <inheritdoc />
public class FlowBreakdownService(
    ITransactionRepository transactions,
    IBankAccountRepository accounts,
    ITransferDetectionService transferDetection,
    ICounterpartyClassificationService counterpartyClassification) : IFlowBreakdownService
{
    private readonly ITransactionRepository _transactions = transactions ?? throw new ArgumentNullException(nameof(transactions));
    private readonly IBankAccountRepository _accounts = accounts ?? throw new ArgumentNullException(nameof(accounts));
    private readonly ITransferDetectionService _transferDetection = transferDetection ?? throw new ArgumentNullException(nameof(transferDetection));
    private readonly ICounterpartyClassificationService _counterpartyClassification = counterpartyClassification ?? throw new ArgumentNullException(nameof(counterpartyClassification));

    private const int HistoryMonths = 120;
    private const string CreditType = "credit";
    private const string DebitType = "debit";
    private const string OutDirection = "out";

    /// <inheritdoc />
    public async Task<FlowBreakdown> GetBreakdownAsync(
        Guid userId,
        string month,
        int months = 6,
        CancellationToken ct = default)
    {
        var items = await BuildItemsAsync(
            userId, months, d => d.ToString("yyyy-MM") == month, ct);
        return new FlowBreakdown(month, items);
    }

    /// <inheritdoc />
    public async Task<FlowBreakdown> GetRangeBreakdownAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        int months = 6,
        CancellationToken ct = default)
    {
        var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        // `to` is a whole day: everything before the next midnight.
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var items = await BuildItemsAsync(userId, months, d => d >= start && d < end, ct);
        return new FlowBreakdown(string.Empty, items, from, to);
    }

    /// <inheritdoc />
    public async Task<FlowBreakdown> GetRangeBreakdownUnscopedAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        int months = 6,
        CancellationToken ct = default)
    {
        var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var items = await BuildItemsAsync(userId, months, d => d >= start && d < end, ct, unscoped: true);
        return new FlowBreakdown(string.Empty, items, from, to);
    }

    /// <inheritdoc />
    public async Task<SpendingSummary> GetSpendingSummaryAsync(
        Guid userId,
        Guid? accountId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default)
    {
        var range = await GetRangeBreakdownAsync(
            userId,
            from ?? DateOnly.MinValue,
            to ?? DateOnly.FromDateTime(DateTime.UtcNow),
            HistoryMonths,
            ct);

        var inScope = range.Items
            .Where(i => accountId is null || i.AccountId == accountId)
            .ToList();
        var spending = inScope.Where(i => i.Bucket == FlowBuckets.Spending).ToList();
        var notSpending = inScope
            .Where(i => i.Direction == OutDirection && i.Bucket != FlowBuckets.Spending)
            .Select(i => i.TransactionId)
            .ToList();

        // Largest first, so the head is the top category and the amounts add up to the outflow.
        var categories = spending
            .GroupBy(i => i.Category ?? CategoryKeys.Uncategorized)
            .Select(g => new CategorySpendUsd(g.Key, g.Sum(i => i.AmountUsd)))
            .OrderByDescending(c => c.AmountUsd)
            .ToList();

        return new SpendingSummary(
            spending.Sum(i => i.AmountUsd),
            categories.FirstOrDefault()?.Category,
            categories,
            notSpending,
            inScope.Where(i => i.Bucket == FlowBuckets.Income).Sum(i => i.AmountUsd));
    }

    /// <inheritdoc />
    public async Task<MerchantSpend?> GetMerchantSpendAsync(
        Guid userId,
        Guid transactionId,
        DateOnly from,
        CancellationToken ct = default)
    {
        var range = await GetRangeBreakdownAsync(
            userId, from, DateOnly.FromDateTime(DateTime.UtcNow), HistoryMonths, ct);

        var chosen = range.Items.FirstOrDefault(i => i.TransactionId == transactionId);
        if (chosen is null || (chosen.Bucket != FlowBuckets.Spending && chosen.Bucket != FlowBuckets.Income))
            return null;

        var merchant = MerchantKey(chosen);
        if (merchant == MerchantNameNormalizer.UnknownKey)
            return null;

        var rows = range.Items
            .Where(i => i.Bucket == chosen.Bucket && MerchantKey(i) == merchant)
            .ToList();
        return new MerchantSpend(chosen.Direction, rows.Sum(i => i.AmountUsd), rows.Count);
    }

    private static string MerchantKey(FlowBreakdownItem item)
        => MerchantNameNormalizer.NormalizeDetectionKey(item.MerchantName, item.Description);

    private async Task<List<FlowBreakdownItem>> BuildItemsAsync(
        Guid userId,
        int months,
        Func<DateTime, bool> inRange,
        CancellationToken ct,
        bool unscoped = false)
    {
        // Mirrors MoneyFlowStatisticsService step for step: same window, same account-currency
        // map, same shared classification entry point (memoized per request), same transfer
        // detection over the non-counterparty remainder.
        var accountList = unscoped
            ? await _accounts.GetByUserIdUnscopedAsync(userId, ct)
            : await _accounts.GetByUserIdAsync(userId, ct);
        var accountsById = accountList.ToDictionary(a => a.Id);
        var accountCurrencies = accountsById.ToDictionary(kv => kv.Key, kv => kv.Value.Currency);

        var since = MonthWindow.StartOfMonthsAgo(months);
        var txList = (unscoped
            ? await _transactions.GetByUserIdSinceUnscopedAsync(userId, since, ct)
            : await _transactions.GetByUserIdSinceAsync(userId, since, ct)).ToList();

        var classification = await _counterpartyClassification.ClassifyForWindowAsync(userId, months, ct);
        var matches = classification.Matches ?? new Dictionary<Guid, CounterpartyMatch>();
        var matchedIds = classification.MatchedTransactionIds;

        var nonCounterpartyTx = txList.Where(t => !matchedIds.Contains(t.Id)).ToList();
        var transferIds = _transferDetection.DetectTransferTransactionIds(nonCounterpartyTx, accountCurrencies);

        var items = txList
            .Where(t => t.IsActive
                        && (t.TransactionType == CreditType || t.TransactionType == DebitType)
                        && inRange(t.PostedDate ?? t.TransactionDate))
            .Select(t =>
            {
                var isCredit = t.TransactionType == CreditType;
                var (bucket, counterparty) = Classify(t, isCredit, matches, transferIds);
                var currency = accountCurrencies.TryGetValue(t.AccountId, out var cur) ? cur : "UNKNOWN";
                accountsById.TryGetValue(t.AccountId, out var account);

                return new FlowBreakdownItem(
                    t.Id,
                    t.AccountId,
                    account?.BankName ?? "Unknown",
                    account?.AccountNumberLast4 ?? "",
                    currency,
                    t.Amount,
                    CurrencyConverter.ToUsd(t.Amount, currency),
                    t.PostedDate ?? t.TransactionDate,
                    t.Description,
                    t.MerchantName,
                    t.MerchantCategory,
                    isCredit ? "in" : OutDirection,
                    bucket,
                    counterparty?.Name,
                    counterparty?.FlowRole,
                    t.Mcc);
            })
            .OrderByDescending(i => i.Date)
            .ToList();

        return items;
    }

    private static (string Bucket, CounterpartyMatch? Counterparty) Classify(
        Transaction t,
        bool isCredit,
        IReadOnlyDictionary<Guid, CounterpartyMatch> matches,
        HashSet<Guid> transferIds)
    {
        if (matches.TryGetValue(t.Id, out var counterparty))
        {
            var bucket = counterparty.FlowRole switch
            {
                FlowRoles.Investment => isCredit ? FlowBuckets.InvestmentReturn : FlowBuckets.Invested,
                FlowRoles.SelfRouting => FlowBuckets.ExcludedRouting,
                _ => isCredit ? FlowBuckets.Income : FlowBuckets.Spending,
            };
            return (bucket, counterparty);
        }

        if (transferIds.Contains(t.Id))
            return (FlowBuckets.ExcludedPair, null);

        if (CategoryKeys.IsTransfer(t.MerchantCategory))
            return (FlowBuckets.ExcludedTransfer, null);

        return (isCredit ? FlowBuckets.Income : FlowBuckets.Spending, null);
    }
}
