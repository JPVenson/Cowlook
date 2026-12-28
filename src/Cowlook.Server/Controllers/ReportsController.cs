using System.Text.Json;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Operations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

/// <summary>Takes what browsers send by themselves. Not part of the unified API: no program of cowlook calls it (architecture/10, section 9.4).</summary>
[ApiExplorerSettings(IgnoreApi = true), EnableRateLimiting(RateLimits.Diagnostics)]
public sealed class ReportsController(ContentPolicyLog log) : ControllerBase
{
    [HttpPost(ContentPolicyReport.Path), RequestSizeLimit(ContentPolicyReport.MaxBytes), Consumes(ContentPolicyReport.ContentType)]
    public async Task<IActionResult> ReportContentPolicyAsync(CancellationToken cancellationToken)
    {
        // WebKit says that its reports are for nothing in particular.
        var headers = Request.Headers;
        if ((headers.TryGetValue("Sec-Fetch-Site", out var site) && site != "same-origin")
            || (headers.TryGetValue("Sec-Fetch-Dest", out var destination) && destination != "report" && destination != "empty"))
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            if ((await JsonSerializer.DeserializeAsync(Request.Body, ContentPolicyJson.Default.ContentPolicyReportEnvelope, cancellationToken))?.Report is { } report)
            {
                log.Write(report);
            }

            return NoContent();
        }
        catch (JsonException)
        {
            return BadRequest();
        }
        catch (BadHttpRequestException exception)
        {
            return StatusCode(exception.StatusCode); // It is too large.
        }
    }
}
