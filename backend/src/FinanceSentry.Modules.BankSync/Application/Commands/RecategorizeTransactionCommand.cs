namespace FinanceSentry.Modules.BankSync.Application.Commands;

using FinanceSentry.Core.Auditing;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Domain;
using FinanceSentry.Modules.BankSync.Application.Services;
using FinanceSentry.Modules.BankSync.Application.Services.CategoryMapping;
using FinanceSentry.Modules.BankSync.Domain.Repositories;

public enum RecategorizeOutcome
{
    /// <summary>The transaction now carries the requested category.</summary>
    Changed,

    /// <summary>It already carried it; nothing was written.</summary>
    Unchanged,

    /// <summary>No active transaction of the caller has that id.</summary>
    NotFound,

    /// <summary>The requested category is not in the canonical list.</summary>
    UnknownCategory,

    /// <summary>The move would change what the transaction is in the money flow (see <see cref="RecategorizeTransactionCommandHandler.AffectsMoneyFigures"/>).</summary>
    FlowCategory,
}

/// <param name="PreviousCategory">What the transaction was filed under; PUT it back to undo the change.</param>
public sealed record RecategorizeTransactionResult(RecategorizeOutcome Outcome, string? PreviousCategory, string? Category);

/// <summary>
/// The groups a transaction's category can be changed within without moving a money figure; see
/// <see cref="RecategorizeTransactionCommandHandler.ChangeGroupOf"/>. The category list carries each category's group,
/// so a client offers only the moves this handler accepts.
/// </summary>
public static class CategoryChangeGroups
{
    /// <summary>Decides how a transaction counts in the money flow: never changed by hand.</summary>
    public const string Fixed = "fixed";

    /// <summary>The day-to-day spend set (food, transport, merchandise, entertainment, personal care).</summary>
    public const string Daily = "daily";

    /// <summary>Every other spending category, uncategorised included.</summary>
    public const string Other = "other";
}

/// <summary>
/// Files one transaction under another spending category. Reversible by construction: the result names the previous
/// category, and the same command with it puts the transaction back. The change is recorded on the audit trail as
/// <paramref name="Actor"/> (ids and the field name, never a value) before it commits.
/// <para>
/// Not durable: nothing marks the row as a manual choice, so a later operator recategorise pass
/// (<c>RecategorizationCommand</c> via <c>TransactionRecategorizationService.ReResolveFromStoredSignal</c>) re-resolves
/// every row from its stored signal and can silently put the previous category back, with no audit entry. PUT again
/// to redo the change.
/// </para>
/// </summary>
public sealed record RecategorizeTransactionCommand(Guid UserId, Guid TransactionId, string Category, AuditActorKind Actor)
    : ICommand<RecategorizeTransactionResult>;

public sealed class RecategorizeTransactionCommandHandler(
    ITransactionRepository transactions,
    ICategoryReadService categories,
    IAuditTrail auditTrail)
    : ICommandHandler<RecategorizeTransactionCommand, RecategorizeTransactionResult>
{
    /// <summary>
    /// The categories that decide how a transaction counts in the money flow: income, transfers (never spend or
    /// cash-flow), loan payments and rent-and-utilities (the committed outflow categories,
    /// <c>CommittedOutflowPolicy</c>). Moving a transaction into or out of one changes money figures, not only a label,
    /// so it is not a reversible recategorisation and is refused. <see cref="CategoryKeys.FamilySupport"/> is here too:
    /// the counterparty classification computes it and no row stores it, so no row is filed under it by hand.
    /// </summary>
    public static readonly IReadOnlySet<string> FlowCategories = new HashSet<string>(StringComparer.Ordinal)
    {
        CategoryKeys.Income,
        CategoryKeys.TransferIn,
        CategoryKeys.TransferOut,
        CategoryKeys.LoanPayments,
        CategoryKeys.RentAndUtilities,
        CategoryKeys.FamilySupport,
    };

    /// <summary>
    /// The group a category moves within (<see cref="CategoryChangeGroups"/>): a flow category moves nowhere, and the
    /// rest move only inside the day-to-day spend set the coverage sentinel reads
    /// (<see cref="CoverageGapDetector.DailyCategories"/>) or only outside it. No category (null) is
    /// <see cref="CategoryKeys.Uncategorized"/>, outside the set.
    /// </summary>
    public static string ChangeGroupOf(string? category)
    {
        if (category is not null && FlowCategories.Contains(category))
            return CategoryChangeGroups.Fixed;
        return category is not null && CoverageGapDetector.DailyCategories.Contains(category)
            ? CategoryChangeGroups.Daily
            : CategoryChangeGroups.Other;
    }

    /// <summary>
    /// Whether the move changes a money figure: either end is a flow category, or it crosses the edge of the day-to-day
    /// spend set; a move inside that set, or inside the rest, leaves every total as it was.
    /// </summary>
    public static bool AffectsMoneyFigures(string? previous, string category)
    {
        var group = ChangeGroupOf(category);
        return group == CategoryChangeGroups.Fixed || group != ChangeGroupOf(previous);
    }

    private const string ResourceType = "transaction";
    private const string FieldName = "MerchantCategory";

    public async Task<RecategorizeTransactionResult> Handle(RecategorizeTransactionCommand command, CancellationToken ct)
    {
        var transaction = await transactions.GetByIdAsync(command.TransactionId, ct);
        if (transaction is null || !transaction.IsActive || transaction.UserId != command.UserId)
            return new RecategorizeTransactionResult(RecategorizeOutcome.NotFound, null, null);

        var previous = transaction.MerchantCategory;
        var requested = command.Category?.Trim() ?? string.Empty;

        var known = await categories.GetAllAsync(ct);
        var category = known.FirstOrDefault(c => string.Equals(c.Key, requested, StringComparison.Ordinal))?.Key;
        if (category is null)
            return new RecategorizeTransactionResult(RecategorizeOutcome.UnknownCategory, previous, null);

        if (AffectsMoneyFigures(previous, category))
            return new RecategorizeTransactionResult(RecategorizeOutcome.FlowCategory, previous, category);

        if (string.Equals(previous ?? CategoryKeys.Uncategorized, category, StringComparison.Ordinal))
            return new RecategorizeTransactionResult(RecategorizeOutcome.Unchanged, previous, category);

        await auditTrail.RecordAsync(
            new AuditEntry(command.UserId, command.UserId, command.Actor, AuditAction.Update, ResourceType, transaction.Id, [FieldName]),
            ct);

        // The category was judged safe to move from what it held then; a sync or a bulk pass that changed it
        // meanwhile gets judged again.
        if (!await transactions.TryMoveCategoryAsync(transaction.Id, previous, category, ct))
        {
            await transactions.ReloadAsync(transaction, ct);
            return await Handle(command, ct);
        }

        return new RecategorizeTransactionResult(RecategorizeOutcome.Changed, previous, category);
    }
}
