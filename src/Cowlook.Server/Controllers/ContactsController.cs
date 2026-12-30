using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Groupware;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix)]
public sealed class ContactsController(IContactService contacts) : ApiControllerBase
{
    [HttpPost(Routes.ContactWindow), RequestSizeLimit(16 * 1024), TakesBody, Problems(ProblemCodes.NotFound)]
    public Task<ContactWindow> QueryAsync([FromBody] ContactQuery query, CancellationToken cancellationToken) => contacts.QueryAsync(Scope, query, cancellationToken);

    [HttpGet(Routes.ContactPhotos)]
    public Task<ContactPhotoList> ListPhotosAsync(CancellationToken cancellationToken) => contacts.ListPhotosAsync(Scope, cancellationToken);

    /// <summary>Contacts that are probably the same person: they have an address or the whole name in common.</summary>
    [HttpGet(Routes.ContactDuplicates)]
    public Task<ContactDuplicateList> ListDuplicatesAsync(CancellationToken cancellationToken) => contacts.ListDuplicatesAsync(Scope, cancellationToken);

    /// <summary>Makes one contact out of several.</summary>
    [HttpPost(Routes.Contacts + "/{contactId:guid}/" + Routes.ContactMerge), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody, Problems(ProblemCodes.StateMismatch)]
    public Task<ContactDetail> MergeAsync(Guid contactId, [FromBody] ContactMergeRequest request, CancellationToken cancellationToken) => contacts.MergeAsync(Scope, contactId, request, cancellationToken);

    [HttpGet(Routes.Contacts + "/{contactId:guid}"), Problems(ProblemCodes.NotFound)]
    public Task<ContactDetail> GetAsync(Guid contactId, CancellationToken cancellationToken) => contacts.GetAsync(Scope, contactId, cancellationToken);

    [HttpPost(Routes.Contacts), RequestSizeLimit(128 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<ContactDetail> CreateAsync([FromBody] ContactCreateRequest request, CancellationToken cancellationToken) => contacts.CreateAsync(Scope, request, cancellationToken);

    [HttpPatch(Routes.Contacts + "/{contactId:guid}"), RequestSizeLimit(128 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody, AcceptsIfMatch]
    [Problems(ProblemCodes.StateMismatch)]
    public Task<ContactDetail> ChangeAsync(Guid contactId, [FromBody] ContactChangeRequest request, CancellationToken cancellationToken) =>
        contacts.ChangeAsync(Scope, contactId, request, IfMatch.Read(Request), cancellationToken);

    [HttpPost(Routes.Contacts + "/{contactId:guid}/" + Routes.ContactMove), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody, Problems(ProblemCodes.StateMismatch)]
    public async Task<IActionResult> MoveAsync(Guid contactId, [FromBody] ContactMoveRequest request, CancellationToken cancellationToken)
    {
        await contacts.MoveAsync(Scope, contactId, request, cancellationToken);
        return NoContent();
    }

    [HttpDelete(Routes.Contacts + "/{contactId:guid}"), EnableRateLimiting(RateLimits.Write), GroupwareProblems, AcceptsIfMatch, Problems(ProblemCodes.StateMismatch)]
    public async Task<IActionResult> DeleteAsync(Guid contactId, CancellationToken cancellationToken)
    {
        await contacts.DeleteAsync(Scope, contactId, IfMatch.Read(Request), cancellationToken);
        return NoContent();
    }
}
