using System.ComponentModel.DataAnnotations;
using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Rules;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix + "/" + Routes.Accounts + "/{accountId:guid}")]
public sealed class RulesController(IMailboxFilterService filters, IRuleMatchService matches) : ApiControllerBase
{
    // A script has at most 1 MiB, and the rules are only one part of it.
    private const int MaxBytes = 2 * 1024 * 1024;

    /// <param name="refresh">Ask the mail server first, instead of answering with what it said last.</param>
    [HttpGet(Routes.Rules)]
    [Problems(ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused,
        ProblemCodes.PermissionDenied, ProblemCodes.UnsupportedByAccount)]
    public async Task<RuleSetDocument> GetAsync(Guid accountId, [FromQuery] bool refresh, CancellationToken cancellationToken) =>
        WithEtag(await filters.GetRulesAsync(Scope, accountId, refresh, cancellationToken));

    /// <summary>Replaces all rules at once, because their order counts (D-71).</summary>
    [HttpPut(Routes.Rules), RequestSizeLimit(MaxBytes), EnableRateLimiting(RateLimits.Write), AcceptsIfMatch(IsRequired = true)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.PayloadTooLarge,
        ProblemCodes.UnsupportedMediaType, ProblemCodes.PreconditionRequired, ProblemCodes.StateMismatch, ProblemCodes.Conflict,
        ProblemCodes.UnsupportedByAccount, ProblemCodes.LimitExceeded, ProblemCodes.OverQuota, ProblemCodes.PolicyViolation,
        ProblemCodes.RulesForeignScript, ProblemCodes.RulesScriptRejected, ProblemCodes.PermissionDenied, ProblemCodes.ProviderUnreachable,
        ProblemCodes.ProviderRefused)]
    public async Task<ActionResult<RuleSetDocument>> ReplaceAsync(
        Guid accountId, [FromBody] RuleSetUpdate update, CancellationToken cancellationToken) =>
        TryReadIfMatch(out var etag, out var problem)
            ? WithEtag(await filters.ReplaceRulesAsync(Scope, accountId, update, etag, Client, cancellationToken))
            : problem;

    /// <param name="which"><c>active</c> for the filter that runs now, <c>previous</c> for the one from before cowlook.</param>
    [HttpGet(Routes.RuleScript)]
    [Problems(ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused,
        ProblemCodes.PermissionDenied, ProblemCodes.UnsupportedByAccount)]
    public Task<RuleScript> GetScriptAsync(
        Guid accountId, [FromQuery, AllowedValues("active", "previous")] string which = "active", CancellationToken cancellationToken = default) =>
        filters.GetScriptAsync(Scope, accountId, which == "previous", cancellationToken);

    /// <summary>Counts the mail that is already there and a rule applies to. It changes nothing.</summary>
    [HttpPost(Routes.RuleMatches), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody]
    [Problems(ProblemCodes.NotFound, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused, ProblemCodes.PermissionDenied, ProblemCodes.UnsupportedByAccount)]
    public Task<RuleMatches> FindMatchesAsync(Guid accountId, [FromBody] RuleMatchRequest request, CancellationToken cancellationToken) =>
        matches.FindAsync(Scope, accountId, request, cancellationToken);

    /// <summary>Makes cowlook's filter the active one, after the person has seen what is active now (D-72).</summary>
    [HttpPost(Routes.RuleTakeOver), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.PayloadTooLarge,
        ProblemCodes.UnsupportedMediaType, ProblemCodes.StateMismatch, ProblemCodes.Conflict, ProblemCodes.UnsupportedByAccount,
        ProblemCodes.LimitExceeded, ProblemCodes.OverQuota, ProblemCodes.RulesForeignScript, ProblemCodes.RulesScriptRejected,
        ProblemCodes.PermissionDenied, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public async Task<RuleSetDocument> TakeOverAsync(Guid accountId, [FromBody] TakeOverRequest request, CancellationToken cancellationToken) =>
        WithEtag(await filters.TakeOverAsync(Scope, accountId, request, Client, cancellationToken));

    /// <summary>Activates the filter from before cowlook again. cowlook's rules are kept.</summary>
    [HttpPost(Routes.RuleRelease), EnableRateLimiting(RateLimits.Write), AcceptsIfMatch(IsRequired = true)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.NotFound, ProblemCodes.PreconditionRequired, ProblemCodes.StateMismatch,
        ProblemCodes.RulesForeignScript, ProblemCodes.PermissionDenied, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused, ProblemCodes.UnsupportedByAccount)]
    public async Task<ActionResult<RuleSetDocument>> ReleaseAsync(Guid accountId, CancellationToken cancellationToken) =>
        TryReadIfMatch(out var etag, out var problem)
            ? WithEtag(await filters.ReleaseAsync(Scope, accountId, etag, Client, cancellationToken))
            : problem;

    /// <summary>
    /// Undoes what another program has done to cowlook's filter. Without such a change it goes back to the version before the
    /// last change.
    /// </summary>
    [HttpPost(Routes.RuleRestore), EnableRateLimiting(RateLimits.Write), AcceptsIfMatch(IsRequired = true)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.NotFound, ProblemCodes.PreconditionRequired, ProblemCodes.StateMismatch,
        ProblemCodes.Conflict, ProblemCodes.UnsupportedByAccount, ProblemCodes.LimitExceeded, ProblemCodes.OverQuota,
        ProblemCodes.PolicyViolation, ProblemCodes.RulesForeignScript, ProblemCodes.RulesScriptRejected, ProblemCodes.PermissionDenied,
        ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public async Task<ActionResult<RuleSetDocument>> RestoreAsync(Guid accountId, CancellationToken cancellationToken) =>
        TryReadIfMatch(out var etag, out var problem)
            ? WithEtag(await filters.RestoreAsync(Scope, accountId, etag, Client, cancellationToken))
            : problem;

    private RuleSetDocument WithEtag(RuleSetDocument document)
    {
        Response.Headers.ETag = document.Etag;
        return document;
    }
}
