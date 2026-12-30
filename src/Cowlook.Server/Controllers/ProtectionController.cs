using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

/// <summary>What the mail server does with mail before it reaches the mailbox.</summary>
[Route(Routes.ApiPrefix + "/" + Routes.Accounts + "/{accountId:guid}/" + Routes.Protection)]
[Problems(ProblemCodes.NotFound, ProblemCodes.UnsupportedByAccount, ProblemCodes.AccessEnded, ProblemCodes.ProviderUnreachable)]
public sealed class ProtectionController(IProtectionService protection) : ApiControllerBase
{
    [HttpGet]
    public Task<MailProtection> GetAsync(Guid accountId, CancellationToken cancellationToken) => protection.GetAsync(Scope, accountId, cancellationToken);

    /// <summary>Changes what is named and answers with everything.</summary>
    [HttpPatch, RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody]
    public Task<MailProtection> ChangeAsync(Guid accountId, [FromBody] MailProtectionPatch patch, CancellationToken cancellationToken) =>
        protection.ChangeAsync(Scope, accountId, patch, cancellationToken);
}
