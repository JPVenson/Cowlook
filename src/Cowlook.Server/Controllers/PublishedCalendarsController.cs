using Cowlook.Server.Http;
using Cowlook.Server.Services.Groupware;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;

namespace Cowlook.Server.Controllers;

/// <summary>
/// Calendars people have published. Programs of others come here without a session, so nothing in the answer tells whether an address was right once,
/// and a cookie that happens to come along means nothing.
/// </summary>
[EnableRateLimiting(RateLimits.Published)]
public sealed class PublishedCalendarsController(ICalendarPublishingService publishing) : ControllerBase
{
    [HttpGet("publish/{secret}.ics")]
    public async Task<IActionResult> GetAsync(string secret, CancellationToken cancellationToken)
    {
        var known = Request.Headers.IfNoneMatch is [{ } header] ? header.Trim('"') : null;
        if (await publishing.ReadAsync(secret, known, cancellationToken) is not { } calendar)
        {
            return NotFound();
        }

        Response.Headers.ETag = $"\"{calendar.Version}\"";
        Response.Headers.CacheControl = "private, max-age=600";
        Response.Headers.Pragma = default;
        if (calendar.File is not { } file)
        {
            return StatusCode(StatusCodes.Status304NotModified);
        }

        var disposition = new ContentDispositionHeaderValue("attachment");
        disposition.SetHttpFileName(file.Name);
        Response.Headers.ContentDisposition = disposition.ToString();
        return new FileStreamResult(file.Content, "text/calendar; charset=utf-8");
    }
}
