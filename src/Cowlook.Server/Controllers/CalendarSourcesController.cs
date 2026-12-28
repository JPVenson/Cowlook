using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Groupware;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

/// <summary>Calendars from the web and from other servers. The list of calendars names the sources, too.</summary>
[Route(Routes.ApiPrefix)]
public sealed class CalendarSourcesController(ICalendarSourceService sources) : ApiControllerBase
{
    [HttpPost(Routes.CalendarSources), RequestSizeLimit(16 * 1024), EnableRateLimiting(RateLimits.Connect), TakesBody]
    [Problems(ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.PolicyViolation, ProblemCodes.LimitExceeded, ProblemCodes.CredentialsRefused,
        ProblemCodes.NoCalendar, ProblemCodes.ProviderUnreachable)]
    public Task<CalendarSourceSummary> CreateAsync([FromBody] CalendarSourceCreateRequest request, CancellationToken cancellationToken) =>
        sources.CreateAsync(Scope, request, cancellationToken);

    [HttpPatch(Routes.CalendarSources + "/{sourceId:guid}"), RequestSizeLimit(16 * 1024), EnableRateLimiting(RateLimits.Connect), TakesBody]
    [Problems(ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.PolicyViolation, ProblemCodes.LimitExceeded, ProblemCodes.CredentialsRefused,
        ProblemCodes.NoCalendar, ProblemCodes.ProviderUnreachable)]
    public Task<CalendarSourceSummary> ChangeAsync(Guid sourceId, [FromBody] CalendarSourceChangeRequest request, CancellationToken cancellationToken) =>
        sources.ChangeAsync(Scope, sourceId, request, cancellationToken);

    /// <summary>Removes the source with its calendars from cowlook. Where they come from, nothing changes.</summary>
    [HttpDelete(Routes.CalendarSources + "/{sourceId:guid}"), EnableRateLimiting(RateLimits.Write), Problems(ProblemCodes.NotFound)]
    public async Task<IActionResult> DeleteAsync(Guid sourceId, CancellationToken cancellationToken)
    {
        await sources.DeleteAsync(Scope, sourceId, cancellationToken);
        return NoContent();
    }
}
