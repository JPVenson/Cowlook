using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Groupware;

public interface IRoomService
{
    /// <summary>The rooms and things people of this mail server can book.</summary>
    /// <exception cref="ResourceNotFoundException">There is no such account.</exception>
    /// <exception cref="RequestRefusedException">It is an account of another server.</exception>
    /// <exception cref="BackEndUnavailableException">mailcow did not answer.</exception>
    Task<RoomList> ListAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken);
}
