namespace FinanceSentry.Modules.BankSync.API.Controllers;

using FinanceSentry.Core.Api;
using FinanceSentry.Core.Auditing;
using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Modules.BankSync.Application.Commands;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

/// <summary>
/// The person's own Change category on the Transactions detail: the same reversible recategorisation the fleet agent
/// has (<see cref="RecategorizeTransactionCommandHandler"/>), recorded on the audit trail as the person's session.
/// </summary>
[ApiController]
[Authorize]
[Route("accounts/transactions")]
public class TransactionCategoryController(
    ICommandHandler<RecategorizeTransactionCommand, RecategorizeTransactionResult> recategorize) : ControllerBase
{
    // ── PUT /api/v1/accounts/transactions/{id}/category ──────────────────────

    /// <summary>
    /// Files the caller's transaction under another category of the same change group (<c>changeGroup</c> on
    /// <c>GET /categories</c>). The response names the previous category: PUT it back to undo. A move out of its group,
    /// or into or out of the fixed group, answers 409: it would change a money figure, not a label.
    /// </summary>
    [HttpPut("{id:guid}/category")]
    public async Task<IActionResult> Recategorize(Guid id, [FromBody] RecategorizeRequest body, CancellationToken ct)
    {
        var result = await recategorize.Handle(
            new RecategorizeTransactionCommand(User.RequireUserId(), id, body.Category, AuditActorKind.OwnerSession), ct);

        return result.Outcome switch
        {
            RecategorizeOutcome.Changed or RecategorizeOutcome.Unchanged =>
                Ok(new RecategorizeResponse(id, result.PreviousCategory, result.Category!, result.Outcome == RecategorizeOutcome.Changed)),
            RecategorizeOutcome.NotFound =>
                NotFound(new ApiErrorBody("Transaction not found.", "TRANSACTION_NOT_FOUND")),
            RecategorizeOutcome.UnknownCategory =>
                BadRequest(new ApiErrorBody("Unknown category.", "UNKNOWN_CATEGORY")),
            _ => Conflict(new ApiErrorBody(
                "That category would change your money figures, so the transaction keeps its category.",
                "CATEGORY_AFFECTS_MONEY_FLOW")),
        };
    }
}

public record RecategorizeRequest(string Category);

/// <param name="PreviousCategory">The category before the call (null when it had none); PUT it back to undo.</param>
/// <param name="Changed">False when the transaction already carried the category.</param>
public record RecategorizeResponse(Guid TransactionId, string? PreviousCategory, string Category, bool Changed);
