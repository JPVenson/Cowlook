using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Groupware;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix)]
public sealed class CalendarsController(ICalendarService calendars) : ApiControllerBase
{
    [HttpGet(Routes.Calendars)]
    public Task<CalendarListResponse> ListAsync(CancellationToken cancellationToken) => calendars.ListAsync(Scope, cancellationToken);

    [HttpPost(Routes.Calendars), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<CalendarSummary> CreateAsync([FromBody] CalendarCreateRequest request, CancellationToken cancellationToken) =>
        calendars.CreateAsync(Scope, request, cancellationToken);

    [HttpPatch(Routes.Calendars + "/{calendarId:guid}"), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<CalendarSummary> ChangeAsync(Guid calendarId, [FromBody] CalendarChangeRequest request, CancellationToken cancellationToken) =>
        calendars.ChangeAsync(Scope, calendarId, request, cancellationToken);

    /// <summary>Deletes the calendar at the server, with everything in it.</summary>
    [HttpDelete(Routes.Calendars + "/{calendarId:guid}"), EnableRateLimiting(RateLimits.Write), GroupwareProblems]
    public async Task<IActionResult> DeleteAsync(Guid calendarId, CancellationToken cancellationToken)
    {
        await calendars.DeleteAsync(Scope, calendarId, cancellationToken);
        return NoContent();
    }

    /// <summary>Compares calendars, tasks and contacts with the server now instead of within a minute.</summary>
    [HttpPost(Routes.CalendarRefresh), EnableRateLimiting(RateLimits.Write)]
    public Task<CalendarRefreshResponse> RefreshAsync(CancellationToken cancellationToken) => calendars.RefreshAsync(Scope, cancellationToken);
}
