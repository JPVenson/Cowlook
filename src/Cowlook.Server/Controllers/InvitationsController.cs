using System.ComponentModel.DataAnnotations;
using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Groupware;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix + "/" + Routes.Messages + "/{messageId:guid}")]
public sealed class InvitationsController(IInvitationService invitations) : ApiControllerBase
{
    /// <summary>What an opened message says about an event, compared with the calendar.</summary>
    /// <param name="zone">IANA id of the display zone.</param>
    [HttpGet(Routes.Invitation), Problems(ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<InvitationCard> GetAsync(Guid messageId, [FromQuery, Required] string zone, CancellationToken cancellationToken) =>
        invitations.GetAsync(Scope, messageId, zone, cancellationToken);

    [HttpPost(Routes.InvitationRespond), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<InvitationCard> AnswerAsync(Guid messageId, [FromBody] InvitationAnswerRequest request, CancellationToken cancellationToken) =>
        invitations.AnswerAsync(Scope, messageId, request, cancellationToken);

    [HttpPost(Routes.InvitationApply), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<InvitationCard> ApplyAsync(Guid messageId, [FromBody] InvitationApplyRequest request, CancellationToken cancellationToken) =>
        invitations.ApplyAsync(Scope, messageId, request, cancellationToken);
}
