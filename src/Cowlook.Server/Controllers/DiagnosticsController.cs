using Cowlook.Contracts;
using Cowlook.Server.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix)]
public sealed class DiagnosticsController : ApiControllerBase
{
    /// <summary>Checks a report and drops it. Nothing collects reports yet (WP-216).</summary>
    /// <remarks>Errors before the sign-in or while a session ends are the interesting ones, so it needs no session.</remarks>
    [HttpPost(Routes.ClientErrors), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Diagnostics)]
    [SessionUse(SessionUse.Optional)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.PayloadTooLarge, ProblemCodes.UnsupportedMediaType)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public IActionResult ReportClientError([FromBody] ClientErrorReport report) => NoContent();
}
