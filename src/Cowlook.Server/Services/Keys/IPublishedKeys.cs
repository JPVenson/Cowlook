namespace Cowlook.Server.Services.Keys;

/// <summary>The keys people of this server let everybody find by their address (OpenPGP Web Key Directory, draft-koch-openpgp-webkey-service).</summary>
public interface IPublishedKeys
{
    bool IsOpen { get; }

    /// <param name="hash">Of the part before the @, as the directory writes it.</param>
    /// <returns>The key with this one address in it, or null.</returns>
    Task<byte[]?> FindAsync(string domain, string hash, CancellationToken cancellationToken);
}
