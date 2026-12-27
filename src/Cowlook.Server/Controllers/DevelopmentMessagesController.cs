using System.Text.Json;
using Cowlook.Contracts;
using Cowlook.Server.Api;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Cowlook.Server.Controllers;

[ApiController]
[Route("api/v1/development/messages")]
[DevelopmentOnly]
public sealed class DevelopmentMessagesController(IDevelopmentMailboxService mailbox) : ControllerBase
{
    [HttpPost("query")]
    public async Task<ActionResult<DemoWindow>> Query(CancellationToken cancellationToken)
    {
        if (!Request.HasJsonContentType()) return ProblemResult(415, "unsupported-media-type");
        if (!ApiProblem.WithinLimit(HttpContext, 8192)) return ProblemResult(413, "payload-too-large");
        DemoQuery? query;
        try
        {
            query = await Request.ReadFromJsonAsync(ApiJson.Default.DemoQuery, cancellationToken);
        }
        catch (JsonException) { return ProblemResult(400, "bad-request"); }
        catch (BadHttpRequestException ex) when (ex.StatusCode == 413) { return ProblemResult(413, "payload-too-large"); }
        if (query?.Search is not { Length: <= 512 } || query.Filter is not ("all" or "unread" or "flagged"))
            return ProblemResult(400, "validation-failed");
        try { return Ok(mailbox.Query(SessionCookie.GetScope(HttpContext), query)); }
        catch (KeyNotFoundException) { return ProblemResult(404, "not-found"); }
    }

    [HttpPost("actions")]
    public async Task<ActionResult<DemoMessageActionResult>> ApplyAction(CancellationToken cancellationToken)
    {
        if (!Request.HasJsonContentType()) return ProblemResult(415, "unsupported-media-type");
        if (!ApiProblem.WithinLimit(HttpContext, 16 * 1024)) return ProblemResult(413, "payload-too-large");
        DemoMessageAction? request;
        try
        {
            request = await Request.ReadFromJsonAsync(ApiJson.Default.DemoMessageAction, cancellationToken);
        }
        catch (JsonException) { return ProblemResult(400, "bad-request"); }
        catch (BadHttpRequestException ex) when (ex.StatusCode == 413) { return ProblemResult(413, "payload-too-large"); }
        if (request is null || !request.IsValid()) return ProblemResult(400, "validation-failed");
        try { return Ok(mailbox.Apply(SessionCookie.GetScope(HttpContext), request)); }
        catch (KeyNotFoundException) { return ProblemResult(404, "not-found"); }
    }

    [HttpPost("actions/undo")]
    public async Task<ActionResult<DemoMessageActionResult>> Undo(CancellationToken cancellationToken)
    {
        if (!Request.HasJsonContentType()) return ProblemResult(415, "unsupported-media-type");
        if (!ApiProblem.WithinLimit(HttpContext, 8 * 1024)) return ProblemResult(413, "payload-too-large");
        DemoUndoAction? request;
        try
        {
            request = await Request.ReadFromJsonAsync(ApiJson.Default.DemoUndoAction, cancellationToken);
        }
        catch (JsonException) { return ProblemResult(400, "bad-request"); }
        catch (BadHttpRequestException ex) when (ex.StatusCode == 413) { return ProblemResult(413, "payload-too-large"); }
        if (request is null || !request.IsValid()) return ProblemResult(400, "validation-failed");
        try { return Ok(mailbox.Undo(SessionCookie.GetScope(HttpContext), request)); }
        catch (KeyNotFoundException) { return ProblemResult(404, "not-found"); }
    }

    private ObjectResult ProblemResult(int status, string code)
    {
        var details = new ProblemDetails { Status = status, Type = $"urn:cowlook:problem:{code}", Title = code };
        details.Extensions["code"] = code;
        return StatusCode(status, details);
    }
}
