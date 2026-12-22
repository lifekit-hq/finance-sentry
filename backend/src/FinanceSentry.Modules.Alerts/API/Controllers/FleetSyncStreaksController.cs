namespace FinanceSentry.Modules.Alerts.API.Controllers;

using FinanceSentry.Core.Auth;
using FinanceSentry.Modules.Alerts.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

/// <summary>
/// The Owner's sync streaks for the fleet-agent identity (<c>fleet:read</c>): what the weekly outcome-metrics run reads
/// for Done measure 1. The same answer as <see cref="SyncStreaksController"/>, which a person's session reads; a separate
/// controller because that one's class-level <c>[Authorize]</c> would also demand the user scheme.
/// </summary>
[ApiController]
[Route("fleet/sync-streaks")]
public class FleetSyncStreaksController(SyncStreakService streaks) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = AuthPolicies.RequireFleetRead)]
    public async Task<ActionResult<SyncStreaksResult>> Get(CancellationToken ct) =>
        Ok(await streaks.GetAsync(User.RequireUserId(), ct));
}
