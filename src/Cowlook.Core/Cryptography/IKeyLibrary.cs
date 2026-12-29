namespace Cowlook.Core.Cryptography;

/// <summary>Reads, makes and writes keys. It knows nothing about people and never reaches the network.</summary>
public interface IKeyLibrary
{
    /// <summary>Reads the keys of a PKCS#12 file or of an exported OpenPGP key with their secret halves.</summary>
    /// <exception cref="KeyException"/>
    IReadOnlyList<KeyPair> ReadPairs(ReadOnlyMemory<byte> file, string password);

    /// <summary>Reads certificates and public OpenPGP keys, armoured or binary. Empty for anything else.</summary>
    IReadOnlyList<KeyDescription> ReadPublic(ReadOnlyMemory<byte> file);

    /// <summary>Makes an OpenPGP key. Certificates come from an authority.</summary>
    KeyPair Create(string name, string address, DateTimeOffset now, DateTimeOffset? expiresAt);

    /// <summary>Writes the key as a file for other programs, under a password.</summary>
    byte[] Export(string kind, ReadOnlyMemory<byte> publicData, ReadOnlyMemory<byte> secret, string password);

    /// <summary>The public half as other programs read it: a certificate or an armoured OpenPGP key.</summary>
    byte[] ExportPublic(string kind, ReadOnlyMemory<byte> publicData);

    /// <summary>The public half as short as the header <c>Autocrypt</c> needs it, or null if it cannot go there.</summary>
    byte[]? ExportForHeader(ReadOnlyMemory<byte> publicData, string address, DateTimeOffset now);

    /// <summary>Encrypts a secret with a key that is derived from the passphrase.</summary>
    byte[] Protect(ReadOnlySpan<byte> secret, string passphrase);

    /// <returns>The secret, or null if the passphrase is another one.</returns>
    byte[]? TryOpen(ReadOnlySpan<byte> protectedSecret, string passphrase);
}
