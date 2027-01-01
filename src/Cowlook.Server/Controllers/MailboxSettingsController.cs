using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Rules;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

/// <summary>Automatic replies and forwarding. Each has a version of its own, so a changed rule spoils no open form.</summary>
[Route(Routes.ApiPrefix + "/" + Routes.Accounts + "/{accountId:guid}")]
public sealed class MailboxSettingsController(IMailboxFilterService filters) : ApiControllerBase
{
    [HttpGet(Routes.AutomaticReply)]
    [Problems(ProblemCodes.NotFound, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused, ProblemCodes.PermissionDenied, ProblemCodes.UnsupportedByAccount)]
    public async Task<AutomaticReplyDocument> GetAutomaticReplyAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var document = await filters.GetAutomaticReplyAsync(Scope, accountId, cancellationToken);
        Response.Headers.ETag = document.Etag;
        return document;
    }

    [HttpPut(Routes.AutomaticReply), RequestSizeLimit(1024 * 1024), EnableRateLimiting(RateLimits.Write), AcceptsIfMatch(IsRequired = true)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.TextRefused, ProblemCodes.NotFound, ProblemCodes.PayloadTooLarge,
        ProblemCodes.UnsupportedMediaType, ProblemCodes.PreconditionRequired, ProblemCodes.StateMismatch, ProblemCodes.Conflict,
        ProblemCodes.UnsupportedByAccount, ProblemCodes.LimitExceeded, ProblemCodes.OverQuota, ProblemCodes.RulesForeignScript,
        ProblemCodes.RulesScriptRejected, ProblemCodes.PermissionDenied, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public async Task<ActionResult<AutomaticReplyDocument>> SetAutomaticReplyAsync(
        Guid accountId, [FromBody] AutomaticReplyUpdate update, CancellationToken cancellationToken)
    {
        if (!TryReadIfMatch(out var etag, out var problem))
        {
            return problem;
        }

        var document = await filters.SetAutomaticReplyAsync(Scope, accountId, update, etag, Client, cancellationToken);
        Response.Headers.ETag = document.Etag;
        return document;
    }

    [HttpGet(Routes.Forwarding)]
    [Problems(ProblemCodes.NotFound, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused, ProblemCodes.PermissionDenied, ProblemCodes.UnsupportedByAccount)]
    public async Task<ForwardingDocument> GetForwardingAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var document = await filters.GetForwardingAsync(Scope, accountId, cancellationToken);
        Response.Headers.ETag = document.Etag;
        return document;
    }

    [HttpPut(Routes.Forwarding), RequestSizeLimit(16 * 1024), EnableRateLimiting(RateLimits.Write), AcceptsIfMatch(IsRequired = true)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.PayloadTooLarge,
        ProblemCodes.UnsupportedMediaType, ProblemCodes.PreconditionRequired, ProblemCodes.StateMismatch, ProblemCodes.UnsupportedByAccount,
        ProblemCodes.LimitExceeded, ProblemCodes.OverQuota, ProblemCodes.PolicyViolation, ProblemCodes.RulesForeignScript,
        ProblemCodes.RulesScriptRejected, ProblemCodes.PermissionDenied, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public async Task<ActionResult<ForwardingDocument>> SetForwardingAsync(
        Guid accountId, [FromBody] ForwardingUpdate update, CancellationToken cancellationToken)
    {
        if (!TryReadIfMatch(out var etag, out var problem))
        {
            return problem;
        }

        var document = await filters.SetForwardingAsync(Scope, accountId, update, etag, Client, cancellationToken);
        Response.Headers.ETag = document.Etag;
        return document;
    }
}
