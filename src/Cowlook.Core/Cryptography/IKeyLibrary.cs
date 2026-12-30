namespace Cowlook.Core.Cryptography;

/// <summary>Reads, makes and writes keys. It knows nothing about people and never reaches the network.</summary>
public interface IKeyLibrary
{
    /// <summary>Reads the keys of a PKCS#12 file or of an exported OpenPGP key with their secret halves.</summary>
    /// <exception cref="KeyException"/>
    IReadOnlyList<KeyPair> ReadPairs(ReadOnlyMemory<byte> file, string password);

    /// <summary>Reads certificates and public OpenPGP keys, armoured or binary. Empty for anything else.</summary>
    IReadOnlyList<KeyDescription> ReadPublic(ReadOnlyMemory<byte> file);

    /// <summary>Whether an authority this server trusts has issued the certificate for mail. Always false for OpenPGP.</summary>
    bool IsVouchedFor(string kind, ReadOnlyMemory<byte> publicData);

    /// <summary>Makes an OpenPGP key. Certificates come from an authority.</summary>
    KeyPair Create(string name, string address, DateTimeOffset now, DateTimeOffset? expiresAt);

    /// <summary>Writes the key as a file for other programs, under a password.</summary>
    byte[] Export(string kind, ReadOnlyMemory<byte> publicData, ReadOnlyMemory<byte> secret, string password);

    /// <summary>The public half as other programs read it: a certificate or an armoured OpenPGP key.</summary>
    byte[] ExportPublic(string kind, ReadOnlyMemory<byte> publicData);

    /// <summary>Value of the header <c>Autocrypt</c>, by which the recipients learn the key of the sender. Null if the key cannot go there.</summary>
    string? WriteAutocrypt(ReadOnlyMemory<byte> publicData, string address, DateTimeOffset now);

    /// <summary>The public half of an OpenPGP key with one address in it and nothing else that says who its owner is.</summary>
    /// <returns>Null if the key has not got this address, or nobody could encrypt with it now.</returns>
    byte[]? ExportFor(ReadOnlyMemory<byte> publicData, string address, DateTimeOffset now);

    /// <summary>Reads the key from that header.</summary>
    /// <param name="sender">Of the message. A key for anybody else does not count.</param>
    KeyDescription? ReadAutocrypt(string header, string sender);

    /// <summary>Encrypts a secret with a key that is derived from the passphrase.</summary>
    byte[] Protect(ReadOnlySpan<byte> secret, string passphrase);

    /// <returns>The secret, or null if the passphrase is another one.</returns>
    byte[]? TryOpen(ReadOnlySpan<byte> protectedSecret, string passphrase);
}
