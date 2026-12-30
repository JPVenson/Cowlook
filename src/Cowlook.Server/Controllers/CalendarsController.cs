using System.ComponentModel.DataAnnotations;
using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Groupware;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix)]
public sealed class CalendarsController(ICalendarService calendars, ICalendarImportService imports, ICalendarSharingService sharing, ICalendarPublishingService publishing) : ApiControllerBase
{
    [HttpGet(Routes.Calendars)]
    public Task<CalendarListResponse> ListAsync(CancellationToken cancellationToken) => calendars.ListAsync(Scope, cancellationToken);

    [HttpPost(Routes.Calendars), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<CalendarSummary> CreateAsync([FromBody] CalendarCreateRequest request, CancellationToken cancellationToken) =>
        calendars.CreateAsync(Scope, request, cancellationToken);

    [HttpPatch(Routes.Calendars + "/{calendarId:guid}"), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<CalendarSummary> ChangeAsync(Guid calendarId, [FromBody] CalendarChangeRequest request, CancellationToken cancellationToken) =>
        calendars.ChangeAsync(Scope, calendarId, request, cancellationToken);

    /// <summary>Deletes the calendar at the server, with everything in it. One of a colleague is only taken out of the list.</summary>
    [HttpDelete(Routes.Calendars + "/{calendarId:guid}"), EnableRateLimiting(RateLimits.Write), GroupwareProblems]
    public async Task<IActionResult> DeleteAsync(Guid calendarId, CancellationToken cancellationToken)
    {
        await calendars.DeleteAsync(Scope, calendarId, cancellationToken);
        return NoContent();
    }

    /// <summary>Puts the events of a calendar file into a calendar. The answer says whether the same file has to be sent once more.</summary>
    /// <param name="zone">IANA id of the zone of times that name none.</param>
    /// <param name="start">From the answer to the request before. 0 to begin.</param>
    [HttpPost(Routes.Calendars + "/{calendarId:guid}/" + Routes.CalendarImport), AcceptsFile, EnableRateLimiting(RateLimits.Write), GroupwareProblems]
    [Problems(ProblemCodes.NoCalendar, ProblemCodes.LimitExceeded, ProblemCodes.PayloadTooLarge)]
    public Task<ImportResponse> ImportAsync(Guid calendarId, [FromQuery, Required] string zone, [FromQuery] int start, CancellationToken cancellationToken) =>
        imports.ImportAsync(Scope, calendarId, Request.Body, zone, start, cancellationToken);

    /// <summary>Compares calendars, tasks and contacts with the server now instead of within a minute.</summary>
    [HttpPost(Routes.CalendarRefresh), EnableRateLimiting(RateLimits.Write)]
    public Task<CalendarRefreshResponse> RefreshAsync(CancellationToken cancellationToken) => calendars.RefreshAsync(Scope, cancellationToken);

    /// <summary>Who else may use the calendar.</summary>
    [HttpGet(Routes.Calendars + "/{calendarId:guid}/" + Routes.CalendarShares), Problems(ProblemCodes.NotFound, ProblemCodes.UnsupportedByAccount, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<CalendarShareList> ListSharesAsync(Guid calendarId, CancellationToken cancellationToken) => sharing.ListAsync(Scope, calendarId, cancellationToken);

    [HttpPut(Routes.Calendars + "/{calendarId:guid}/" + Routes.CalendarShares), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<CalendarShareList> ShareAsync(Guid calendarId, [FromBody] CalendarShareRequest request, CancellationToken cancellationToken) =>
        sharing.ShareAsync(Scope, calendarId, request, cancellationToken);

    /// <param name="person">Of an entry of the list. What everybody may do applies to them again.</param>
    [HttpDelete(Routes.Calendars + "/{calendarId:guid}/" + Routes.CalendarShares), EnableRateLimiting(RateLimits.Write), GroupwareProblems]
    public Task<CalendarShareList> UnshareAsync(Guid calendarId, [FromQuery, Required, StringLength(320)] string person, CancellationToken cancellationToken) =>
        sharing.UnshareAsync(Scope, calendarId, person, cancellationToken);

    /// <summary>Whether others can read the calendar at a secret address.</summary>
    [HttpGet(Routes.Calendars + "/{calendarId:guid}/" + Routes.CalendarPublication), Problems(ProblemCodes.NotFound)]
    public Task<CalendarPublication> GetPublicationAsync(Guid calendarId, CancellationToken cancellationToken) => publishing.GetAsync(Scope, calendarId, cancellationToken);

    /// <summary>Publishes it, or changes how much others get to see.</summary>
    [HttpPut(Routes.Calendars + "/{calendarId:guid}/" + Routes.CalendarPublication), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<CalendarPublication> PublishAsync(Guid calendarId, [FromBody] CalendarPublicationRequest request, CancellationToken cancellationToken) =>
        publishing.PublishAsync(Scope, calendarId, request, cancellationToken);

    /// <summary>The address leads nowhere from then on.</summary>
    [HttpDelete(Routes.Calendars + "/{calendarId:guid}/" + Routes.CalendarPublication), EnableRateLimiting(RateLimits.Write), GroupwareProblems]
    public async Task<IActionResult> WithdrawAsync(Guid calendarId, CancellationToken cancellationToken)
    {
        await publishing.WithdrawAsync(Scope, calendarId, cancellationToken);
        return NoContent();
    }

    /// <summary>The calendars of a colleague that this person may see.</summary>
    /// <param name="owner">Address of the colleague.</param>
    [HttpGet(Routes.SharedCalendars), GroupwareProblems]
    public Task<SharedCalendarList> ListSharedAsync([FromQuery, Required] Guid accountId, [FromQuery, Required, StringLength(320)] string owner, CancellationToken cancellationToken) =>
        sharing.ListSharedAsync(Scope, accountId, owner, cancellationToken);

    /// <summary>Adds a calendar of a colleague to those of this person.</summary>
    [HttpPost(Routes.SharedCalendars), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<CalendarSummary> AddSharedAsync([FromBody] SharedCalendarRequest request, CancellationToken cancellationToken) => sharing.AddSharedAsync(Scope, request, cancellationToken);

    /// <summary>When people of this mail server are busy, without what they do.</summary>
    [HttpPost(Routes.BusyTimes), RequestSizeLimit(32 * 1024), GroupwareProblems, TakesBody]
    public Task<BusyTimes> QueryBusyAsync([FromBody] BusyQuery query, CancellationToken cancellationToken) => sharing.ListBusyAsync(Scope, query, cancellationToken);
}
