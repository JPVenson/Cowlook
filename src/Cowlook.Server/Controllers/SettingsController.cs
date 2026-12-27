using System.Text.Json;
using Cowlook.Contracts;
using Cowlook.Core;
using Cowlook.Server.Api;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Cowlook.Server.Controllers;

[ApiController]
[Route("api/v1/settings")]
public sealed class SettingsController(ISettingsApplicationService service) : ControllerBase
{
    [HttpGet]
    public ActionResult<SettingsDocument> Get()
    {
        var document = service.ReadSettings(SessionCookie.GetScope(HttpContext));
        Response.Headers.ETag = document.Etag;
        return Ok(document);
    }

    [HttpPatch]
    public async Task<ActionResult<SettingsDocument>> Patch(CancellationToken cancellationToken)
    {
        if (!Request.HasJsonContentType())
            return ProblemResult(415, "unsupported-media-type");
        if (!ApiProblem.WithinLimit(HttpContext, SettingsPatch.MaxBytes))
            return ProblemResult(413, "payload-too-large");

        SettingsPatch patch;
        try
        {
            using var document = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
            patch = new SettingsPatch(document.RootElement);
        }
        catch (JsonException)
        {
            return ProblemResult(400, "bad-request");
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == 413)
        {
            return ProblemResult(413, "payload-too-large");
        }

        if (patch.Errors.Count != 0)
            return ProblemResult(400, "validation-failed", patch.Errors);

        string[]? ifMatch = null;
        if (Request.Headers.TryGetValue(HeaderNames.IfMatch, out var raw))
        {
            if (!EntityTagHeaderValue.TryParseStrictList(raw, out var tags)
                || (tags.Count != 1 && tags.Any(tag => tag.Equals(EntityTagHeaderValue.Any))))
                return ProblemResult(400, "bad-request");
            ifMatch = tags.Select(tag => tag.ToString()).ToArray();
        }

        var result = service.Update(SessionCookie.GetScope(HttpContext), patch, ifMatch);
        Response.Headers.ETag = result.Current.Etag;
        return result.Matched
            ? Ok(result.Current)
            : ProblemResult(412, "state-mismatch", currentEtag: result.Current.Etag);
    }

    private ObjectResult ProblemResult(int status, string code, object? errors = null, string? currentEtag = null)
    {
        var details = new ProblemDetails { Status = status, Type = $"urn:cowlook:problem:{code}", Title = code };
        details.Extensions["code"] = code;
        if (errors is not null) details.Extensions["errors"] = errors;
        if (currentEtag is not null) details.Extensions["currentEtag"] = currentEtag;
        return StatusCode(status, details);
    }
}
