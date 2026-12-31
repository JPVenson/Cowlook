using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Compose;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

/// <summary>From whom and with which signature somebody writes. Every change answers with the whole, because the parts depend on each other.</summary>
[Route(Routes.ApiPrefix)]
public sealed class SendersController(ISenderService senders, IDraftService drafts) : ApiControllerBase
{
    [HttpGet(Routes.Senders)]
    public Task<SenderOptions> GetAsync(CancellationToken cancellationToken) => senders.GetOptionsAsync(Scope, cancellationToken);

    /// <summary>Asks whether the mailbox may send as an address. This may take a few seconds, because the mail server is asked.</summary>
    [HttpPost(Routes.SenderCheck), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.PayloadTooLarge, ProblemCodes.UnsupportedMediaType)]
    public Task<SenderVerdict> CheckAsync([FromBody] SenderCheck check, CancellationToken cancellationToken) =>
        senders.CheckAsync(Scope, check.AccountId, check.Address, canAsk: true, cancellationToken, check.IsAgain);

    [HttpPut(Routes.Identities), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.AlreadyExists, ProblemCodes.SenderNotGranted, ProblemCodes.PayloadTooLarge, ProblemCodes.UnsupportedMediaType)]
    public Task<SenderOptions> PutIdentityAsync([FromBody] IdentityRequest request, CancellationToken cancellationToken) => senders.PutIdentityAsync(Scope, request, cancellationToken);

    [HttpDelete(Routes.Identities + "/{identityId:guid}"), EnableRateLimiting(RateLimits.Write)]
    public Task<SenderOptions> DeleteIdentityAsync(Guid identityId, CancellationToken cancellationToken) => senders.DeleteIdentityAsync(Scope, identityId, cancellationToken);

    [HttpPut(Routes.Signatures), RequestSizeLimit(256 * 1024), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.TextRefused, ProblemCodes.LimitExceeded, ProblemCodes.PayloadTooLarge, ProblemCodes.UnsupportedMediaType)]
    public async Task<SenderOptions> PutSignatureAsync([FromBody] SignatureRequest request, CancellationToken cancellationToken) =>
        await senders.PutSignatureAsync(Scope, request with { Html = await drafts.KeepPicturesAsync(Scope, request.Html, cancellationToken) }, cancellationToken);

    [HttpDelete(Routes.Signatures + "/{signatureId:guid}"), EnableRateLimiting(RateLimits.Write)]
    public Task<SenderOptions> DeleteSignatureAsync(Guid signatureId, CancellationToken cancellationToken) => senders.DeleteSignatureAsync(Scope, signatureId, cancellationToken);
}
