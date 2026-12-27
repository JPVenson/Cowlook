using System.Text.Json;
using Cowlook.Contracts;
using Cowlook.Server.Api;
using Microsoft.AspNetCore.Mvc;

namespace Cowlook.Server.Controllers;

[ApiController]
[Route("api/v1/diagnostics")]
public sealed class DiagnosticsController : ControllerBase
{
    [HttpPost("client-errors")]
    public async Task<IActionResult> ClientErrors(CancellationToken cancellationToken)
    {
        if (!Request.HasJsonContentType())
            return ProblemResult(415, "unsupported-media-type");
        if (!ApiProblem.WithinLimit(HttpContext, 8 * 1024))
            return ProblemResult(413, "payload-too-large");
        try
        {
            var report = await Request.ReadFromJsonAsync<ClientErrorReport>(cancellationToken);
            return report is null ? ProblemResult(400, "bad-request") : NoContent();
        }
        catch (JsonException)
        {
            return ProblemResult(400, "bad-request");
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == 413)
        {
            return ProblemResult(413, "payload-too-large");
        }
    }

    private ObjectResult ProblemResult(int status, string code)
    {
        var details = new ProblemDetails { Status = status, Type = $"urn:cowlook:problem:{code}", Title = code };
        details.Extensions["code"] = code;
        return StatusCode(status, details);
    }
}
