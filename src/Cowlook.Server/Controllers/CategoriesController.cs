using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Mail;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix + "/" + Routes.Categories)]
public sealed class CategoriesController(ICategoryService categories) : ApiControllerBase
{
    [HttpGet]
    public async Task<CategoryList> ListAsync(CancellationToken cancellationToken) => new(await categories.ListAsync(Scope, cancellationToken));

    [HttpPut, RequestSizeLimit(32 * 1024), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.PayloadTooLarge, ProblemCodes.UnsupportedMediaType)]
    public async Task<CategoryList> ReplaceAsync([FromBody] CategoryList request, CancellationToken cancellationToken) =>
        new(await categories.ReplaceAsync(Scope, request.Items, cancellationToken));
}
