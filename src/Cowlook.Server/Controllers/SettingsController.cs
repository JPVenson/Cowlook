using System.Text.Json;
using Cowlook.Contracts;
using Cowlook.Core.Settings;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix + "/" + Routes.Settings)]
public sealed class SettingsController(ISettingsService settings) : ApiControllerBase
{
    [HttpGet]
    public async Task<SettingsDocument> GetAsync(CancellationToken cancellationToken)
    {
        var document = await settings.GetAsync(Scope, cancellationToken);
        Response.Headers.ETag = document.Etag;
        return document;
    }

    /// <remarks>The body stays raw JSON, because a merge patch tells an absent member from an explicit null.</remarks>
    [HttpPatch, RequestSizeLimit(SettingsPatch.MaxBytes), EnableRateLimiting(RateLimits.Write)]
    [RequestBody(typeof(ViewSettingsPatch)), AcceptsIfMatch]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.StateMismatch, ProblemCodes.PayloadTooLarge,
        ProblemCodes.UnsupportedMediaType)]
    public async Task<ActionResult<SettingsDocument>> PatchAsync(
        [FromBody] JsonElement body, CancellationToken cancellationToken)
    {
        var patch = new SettingsPatch(body);
        if (patch.Errors.Count != 0)
        {
            return (CreateProblem(ProblemCodes.ValidationFailed) with { Errors = patch.Errors }).ToResult();
        }

        if (!TryReadIfMatch(out var ifMatch))
        {
            return CreateProblem(ProblemCodes.BadRequest).ToResult();
        }

        var update = await settings.UpdateAsync(Scope, patch, ifMatch, cancellationToken);
        Response.Headers.ETag = update.Current.Etag;
        return update.IsAccepted
            ? update.Current
            : (CreateProblem(ProblemCodes.StateMismatch) with { CurrentEtag = update.Current.Etag }).ToResult();
    }

    /// <returns>False if the header is malformed. A missing header is no condition.</returns>
    private bool TryReadIfMatch(out string[]? etags)
    {
        etags = null;
        if (!Request.Headers.TryGetValue(HeaderNames.IfMatch, out var header))
        {
            return true;
        }

        if (!EntityTagHeaderValue.TryParseStrictList(header, out var tags)
            || (tags.Count != 1 && tags.Contains(EntityTagHeaderValue.Any)))
        {
            return false;
        }

        etags = [.. tags.Select(tag => tag.ToString())];
        return true;
    }
}
