using System.ComponentModel.DataAnnotations;
using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Groupware;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix)]
public sealed class RemindersController(IReminderService reminders) : ApiControllerBase
{
    /// <summary>Everything that is due and not dismissed, and what becomes due soon.</summary>
    /// <param name="zone">IANA id of the display zone, in which whole days begin.</param>
    /// <param name="hours">How far to look ahead.</param>
    [HttpGet(Routes.Reminders), Problems(ProblemCodes.ValidationFailed)]
    public Task<ReminderListResponse> ListAsync([FromQuery, Required] string zone, [FromQuery, Range(1, 72)] int hours = 24, CancellationToken cancellationToken = default) =>
        reminders.ListAsync(Scope, zone, TimeSpan.FromHours(hours), cancellationToken);

    /// <summary>Unknown ids are left out: the event may be gone.</summary>
    [HttpPost(Routes.ReminderSnooze), RequestSizeLimit(256 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody]
    public async Task<IActionResult> SnoozeAsync([FromBody] ReminderSnoozeRequest request, CancellationToken cancellationToken)
    {
        await reminders.SnoozeAsync(Scope, request.ReminderIds, TimeSpan.FromMinutes(request.Minutes), cancellationToken);
        return NoContent();
    }

    /// <inheritdoc cref="SnoozeAsync"/>
    [HttpPost(Routes.ReminderDismiss), RequestSizeLimit(256 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody]
    public async Task<IActionResult> DismissAsync([FromBody] ReminderDismissRequest request, CancellationToken cancellationToken)
    {
        await reminders.DismissAsync(Scope, request.ReminderIds, cancellationToken);
        return NoContent();
    }
}
