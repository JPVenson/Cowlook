using Cowlook.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix)]
public sealed class DiagnosticsController : ApiControllerBase
{
    /// <summary>Checks a report and drops it. Nothing collects reports yet (WP-216).</summary>
    [HttpPost(Routes.ClientErrors), RequestSizeLimit(8 * 1024)]
    public IActionResult ReportClientError([FromBody] ClientErrorReport report) => NoContent();
}
