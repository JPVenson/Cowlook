using System.ComponentModel.DataAnnotations;
using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

/// <summary>Addresses the mail server has made up. Every change answers with the whole list.</summary>
[Route(Routes.ApiPrefix + "/" + Routes.Accounts + "/{accountId:guid}/" + Routes.TemporaryAddresses)]
[Problems(ProblemCodes.NotFound, ProblemCodes.UnsupportedByAccount, ProblemCodes.AccessEnded, ProblemCodes.ProviderUnreachable)]
public sealed class TemporaryAddressesController(ITemporaryAddressService addresses) : ApiControllerBase
{
    [HttpGet]
    public Task<TemporaryAddressList> ListAsync(Guid accountId, CancellationToken cancellationToken) => addresses.ListAsync(Scope, accountId, cancellationToken);

    [HttpPost, RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody, Problems(ProblemCodes.LimitExceeded)]
    public Task<TemporaryAddressList> AddAsync(Guid accountId, [FromBody] TemporaryAddressRequest request, CancellationToken cancellationToken) => addresses.AddAsync(Scope, accountId, request, cancellationToken);

    [HttpPut("{address}"), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody]
    public Task<TemporaryAddressList> ChangeAsync(Guid accountId, [StringLength(320)] string address, [FromBody] TemporaryAddressRequest request, CancellationToken cancellationToken) =>
        addresses.ChangeAsync(Scope, accountId, address, request, cancellationToken);

    [HttpDelete("{address}"), EnableRateLimiting(RateLimits.Write)]
    public Task<TemporaryAddressList> DeleteAsync(Guid accountId, [StringLength(320)] string address, CancellationToken cancellationToken) => addresses.DeleteAsync(Scope, accountId, address, cancellationToken);
}
