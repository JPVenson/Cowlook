using Cowlook.Contracts;
using Cowlook.Core.Cryptography;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Server.Services.Mail;

namespace Cowlook.Server.Services.Keys;

internal sealed class KeyFinder(IKeyService keys, IKeyLibrary library, IMessageContentService contents, KeyDirectoryClient directory) : IKeyFinder
{
    public async Task<KeyList> AddFromMessageAsync(PrincipalScope scope, Guid messageId, CancellationToken cancellationToken) =>
        await keys.AddOthersAsync(scope, await contents.FindKeysAsync(scope, messageId, cancellationToken), cancellationToken);

    public async Task<KeyList> LookUpAsync(PrincipalScope scope, string address, CancellationToken cancellationToken)
    {
        if (await directory.FindAsync(address, cancellationToken) is not { } data)
        {
            throw new ResourceNotFoundException("key");
        }

        // The directory can answer with anything. Only a key for exactly this address was asked for.
        return await keys.AddOthersAsync(scope, [.. library.ReadPublic(data).Where(key => key.Kind == KeyKinds.OpenPgp && key.Addresses.Contains(address.ToLowerInvariant()))], cancellationToken);
    }
}
