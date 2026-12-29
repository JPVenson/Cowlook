using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Keys;

/// <summary>Gets public keys of other people. All of them are unconfirmed until the person has compared the fingerprint.</summary>
public interface IKeyFinder
{
    /// <summary>Adds the keys a message brings along for its sender.</summary>
    Task<KeyList> AddFromMessageAsync(PrincipalScope scope, Guid messageId, CancellationToken cancellationToken);

    /// <summary>Asks the domain of an address for its key.</summary>
    Task<KeyList> LookUpAsync(PrincipalScope scope, string address, CancellationToken cancellationToken);
}
