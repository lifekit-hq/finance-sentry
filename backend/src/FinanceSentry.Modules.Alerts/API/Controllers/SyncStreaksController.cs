namespace FinanceSentry.Modules.Alerts.API.Controllers;

using FinanceSentry.Core.Auth;
using FinanceSentry.Modules.Alerts.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Authorize]
[Route("sync-streaks")]
public class SyncStreaksController(SyncStreakService streaks) : ControllerBase
{
    /// <summary>Each connected account's current and longest run of days synced without owner action.</summary>
    [HttpGet]
    public async Task<ActionResult<SyncStreaksResult>> Get(CancellationToken ct) =>
        Ok(await streaks.GetAsync(User.RequireUserId(), ct));
}
