using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Operations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix)]
public sealed class DiagnosticsController(ClientErrorLog log) : ApiControllerBase
{
    /// <summary>Writes a report to the log of the server.</summary>
    /// <remarks>Errors before the sign-in or while a session ends are the interesting ones, so it needs no session.</remarks>
    [HttpPost(Routes.ClientErrors), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Diagnostics)]
    [SessionUse(SessionUse.Optional)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.PayloadTooLarge, ProblemCodes.UnsupportedMediaType)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public IActionResult ReportClientError([FromBody] ClientErrorReport report)
    {
        log.Write(report);
        return NoContent();
    }
}
