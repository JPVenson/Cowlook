using Cowlook.Core.Configuration;
using Cowlook.Core.Cryptography;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Keys;

internal sealed class PublishedKeys(IKeyRepository keys, IKeyLibrary library, PublishingOptions publishing, MailServers servers, TimeProvider clock) : IPublishedKeys
{
    public bool IsOpen => publishing.Keys;

    public async Task<byte[]?> FindAsync(string domain, string hash, CancellationToken cancellationToken)
    {
        if (!IsOpen)
        {
            return null;
        }

        var name = new KeyDirectoryName(domain.ToLowerInvariant(), hash);
        foreach (var key in await keys.ListPublishedAsync(name.ToString(), servers.Own.Id, cancellationToken))
        {
            // The mailbox may be gone since the key was published.
            if (key.Addresses.FirstOrDefault(address => KeyDirectoryName.Of(address) == name) is { } address && library.ExportFor(key.PublicData, address, clock.GetUtcNow()) is { } file)
            {
                return file;
            }
        }

        return null;
    }
}
