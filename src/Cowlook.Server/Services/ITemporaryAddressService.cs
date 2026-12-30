using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services;

/// <summary>Addresses mailcow makes up for a mailbox and that end after some time (architecture/02, section 5.6). Every change answers with all of them.</summary>
/// <exception cref="ResourceNotFoundException">There is no such account or address.</exception>
/// <exception cref="RequestRefusedException">The account has no temporary addresses here, or too many.</exception>
/// <exception cref="BackEndUnavailableException">mailcow did not answer.</exception>
public interface ITemporaryAddressService
{
    Task<TemporaryAddressList> ListAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken);

    Task<TemporaryAddressList> AddAsync(PrincipalScope scope, Guid accountId, TemporaryAddressRequest request, CancellationToken cancellationToken);

    /// <summary>Gives an address another end, counted from now.</summary>
    Task<TemporaryAddressList> ChangeAsync(PrincipalScope scope, Guid accountId, string address, TemporaryAddressRequest request, CancellationToken cancellationToken);

    Task<TemporaryAddressList> DeleteAsync(PrincipalScope scope, Guid accountId, string address, CancellationToken cancellationToken);
}
