namespace FinanceSentry.Modules.Budgets.API.Controllers;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Modules.Budgets.API.Responses;
using FinanceSentry.Modules.Budgets.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Authorize]
[Route("budgets")]
public class BudgetsController(
    IQueryHandler<GetBudgetSummaryQuery, BudgetSummaryResponse> getBudgetSummary) : ControllerBase
{
    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(
        [FromQuery] int? year,
        [FromQuery] int? month,
        CancellationToken ct)
    {
        var result = await getBudgetSummary.Handle(
            new GetBudgetSummaryQuery(User.RequireUserId(), year, month), ct);
        return Ok(result);
    }
}
