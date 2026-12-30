using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Mail;
using Microsoft.AspNetCore.Mvc;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix + "/" + Routes.Accounts + "/{accountId:guid}/" + Routes.Newsletters), Problems(ProblemCodes.NotFound)]
public sealed class NewslettersController(IMessageListService messages) : ApiControllerBase
{
    [HttpGet]
    public Task<NewsletterList> ListAsync(Guid accountId, CancellationToken cancellationToken) => messages.ListNewslettersAsync(Scope, accountId, cancellationToken);
}
