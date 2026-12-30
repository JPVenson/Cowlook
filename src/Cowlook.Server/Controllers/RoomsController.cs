using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Groupware;
using Microsoft.AspNetCore.Mvc;

namespace Cowlook.Server.Controllers;

/// <summary>What can be booked for a meeting.</summary>
[Route(Routes.ApiPrefix + "/" + Routes.Accounts + "/{accountId:guid}/" + Routes.Rooms)]
public sealed class RoomsController(IRoomService rooms) : ApiControllerBase
{
    [HttpGet, Problems(ProblemCodes.NotFound, ProblemCodes.UnsupportedByAccount, ProblemCodes.AccessEnded, ProblemCodes.ProviderUnreachable)]
    public Task<RoomList> ListAsync(Guid accountId, CancellationToken cancellationToken) => rooms.ListAsync(Scope, accountId, cancellationToken);
}
