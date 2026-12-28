using System.ComponentModel.DataAnnotations;
using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Groupware;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix)]
public sealed class AddressBooksController(IContactService contacts, IContactImportService imports, IAddressBookSharingService sharing) : ApiControllerBase
{
    [HttpGet(Routes.AddressBooks)]
    public async Task<AddressBookListResponse> ListAsync(CancellationToken cancellationToken) => new(await contacts.ListBooksAsync(Scope, cancellationToken));

    [HttpPost(Routes.AddressBooks), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<AddressBookSummary> CreateAsync([FromBody] AddressBookCreateRequest request, CancellationToken cancellationToken) => contacts.CreateBookAsync(Scope, request, cancellationToken);

    [HttpPatch(Routes.AddressBooks + "/{bookId:guid}"), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<AddressBookSummary> RenameAsync(Guid bookId, [FromBody] AddressBookChangeRequest request, CancellationToken cancellationToken) =>
        contacts.RenameBookAsync(Scope, bookId, request.Name, cancellationToken);

    /// <summary>Deletes an address book with everybody in it. One of a colleague only disappears from the list.</summary>
    [HttpDelete(Routes.AddressBooks + "/{bookId:guid}"), EnableRateLimiting(RateLimits.Write), GroupwareProblems]
    public async Task<IActionResult> DeleteAsync(Guid bookId, CancellationToken cancellationToken)
    {
        await contacts.DeleteBookAsync(Scope, bookId, cancellationToken);
        return NoContent();
    }

    /// <summary>Puts the contacts of a file into an address book. The answer says whether the same file has to be sent once more.</summary>
    /// <param name="start">From the answer to the request before. 0 to begin.</param>
    [HttpPost(Routes.AddressBooks + "/{bookId:guid}/" + Routes.AddressBookImport), AcceptsFile, EnableRateLimiting(RateLimits.Write), GroupwareProblems]
    [Problems(ProblemCodes.NoContacts, ProblemCodes.LimitExceeded, ProblemCodes.PayloadTooLarge)]
    public Task<ImportResponse> ImportAsync(Guid bookId, [FromQuery] int start, CancellationToken cancellationToken) => imports.ImportAsync(Scope, bookId, Request.Body, start, cancellationToken);

    /// <summary>Who may use an address book of this person.</summary>
    [HttpGet(Routes.AddressBooks + "/{bookId:guid}/" + Routes.AddressBookShares), GroupwareProblems]
    public Task<AddressBookShareList> ListSharesAsync(Guid bookId, CancellationToken cancellationToken) => sharing.ListAsync(Scope, bookId, cancellationToken);

    /// <summary>Lets somebody use it, or changes what they may do.</summary>
    [HttpPut(Routes.AddressBooks + "/{bookId:guid}/" + Routes.AddressBookShares), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<AddressBookShareList> ShareAsync(Guid bookId, [FromBody] AddressBookShareRequest request, CancellationToken cancellationToken) =>
        sharing.ShareAsync(Scope, bookId, request, cancellationToken);

    /// <param name="person">As the list names them.</param>
    [HttpDelete(Routes.AddressBooks + "/{bookId:guid}/" + Routes.AddressBookShares), EnableRateLimiting(RateLimits.Write), GroupwareProblems]
    public Task<AddressBookShareList> UnshareAsync(Guid bookId, [FromQuery, Required, StringLength(320)] string person, CancellationToken cancellationToken) =>
        sharing.UnshareAsync(Scope, bookId, person, cancellationToken);

    /// <summary>The address books of a colleague that this person may see.</summary>
    /// <param name="owner">Address of the colleague.</param>
    [HttpGet(Routes.SharedAddressBooks), GroupwareProblems]
    public Task<SharedAddressBookList> ListSharedAsync([FromQuery, Required] Guid accountId, [FromQuery, Required, StringLength(320)] string owner, CancellationToken cancellationToken) =>
        sharing.ListSharedAsync(Scope, accountId, owner, cancellationToken);

    /// <summary>Adds an address book of a colleague to those of this person.</summary>
    [HttpPost(Routes.SharedAddressBooks), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<AddressBookSummary> AddSharedAsync([FromBody] SharedAddressBookRequest request, CancellationToken cancellationToken) => sharing.AddSharedAsync(Scope, request, cancellationToken);
}
