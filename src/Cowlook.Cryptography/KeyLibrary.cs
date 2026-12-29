using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Cowlook.Core.Cryptography;
using Cowlook.Cryptography.OpenPgp;
using Cowlook.Cryptography.SecureMime;
using MimeKit.Cryptography;
using Org.BouncyCastle.Bcpg;
using Org.BouncyCastle.Bcpg.OpenPgp;

namespace Cowlook.Cryptography;

internal sealed class KeyLibrary(TrustedAuthorities authorities, TimeProvider clock) : IKeyLibrary
{
    /// <summary>Of a protected secret: version, rounds, salt, nonce, tag, then the encrypted bytes.</summary>
    private const byte Version = 1;

    private const int Rounds = 600_000;
    private const int MaxRounds = 10_000_000;
    private const int SaltSize = 16;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int HeadSize = 1 + sizeof(int) + SaltSize + NonceSize + TagSize;

    public IReadOnlyList<KeyPair> ReadPairs(ReadOnlyMemory<byte> file, string password)
    {
        var now = clock.GetUtcNow();
        if (PgpKeys.ReadSecretRings(file) is { Count: > 0 } rings)
        {
            return Usable([.. rings.Select(ring => PgpKeys.RemovePassword(ring, password)).Select(ring => new KeyPair(PgpKeys.Describe(PgpKeys.PublicHalfOf(ring), now), ring.GetEncoded()))]);
        }

        return ReadPublic(file).Count > 0 ? throw new KeyException(KeyProblem.NoSecret) : Usable(Certificates.ReadPairs(file, password, now));
    }

    public IReadOnlyList<KeyDescription> ReadPublic(ReadOnlyMemory<byte> file)
    {
        var now = clock.GetUtcNow();
        if (PgpKeys.ReadPublicRings(file) is { Count: > 0 } rings)
        {
            return [.. rings.Select(ring => PgpKeys.Describe(ring, now))];
        }

        // A file can hold the certificate of a person and those of the authorities. Only the first kind has an address.
        var certificates = Certificates.Read(file);
        return [.. certificates.Select(certificate => Certificates.Describe([certificate, .. certificates.Where(other => !ReferenceEquals(other, certificate) && other.GetBasicConstraints() >= 0)], now))
            .Where(key => key.Addresses.Count > 0)];
    }

    public bool IsVouchedFor(string kind, ReadOnlyMemory<byte> publicData) =>
        kind == KeyKinds.SecureMime && Certificates.Read(publicData) is { Count: > 0 } chain && Certificates.HasTrustedIssuer(chain, authorities.Anchors, clock.GetUtcNow());

    public KeyPair Create(string name, string address, DateTimeOffset now, DateTimeOffset? expiresAt)
    {
        var ring = PgpKeys.Create(name, address, now, expiresAt);
        return new(PgpKeys.Describe(PgpKeys.PublicHalfOf(ring), now), ring.GetEncoded());
    }

    public byte[] Export(string kind, ReadOnlyMemory<byte> publicData, ReadOnlyMemory<byte> secret, string password) => kind == KeyKinds.OpenPgp
        ? Armour(PgpKeys.Protect(new(secret.ToArray()), password)) : Certificates.Export(Certificates.Read(publicData), secret, password);

    public byte[] ExportPublic(string kind, ReadOnlyMemory<byte> publicData) => kind == KeyKinds.OpenPgp ? Armour(publicData.Span) : Certificates.Read(publicData)[0].GetEncoded();

    public KeyDescription? ReadAutocrypt(string header, string sender)
    {
        var fields = header.Split(';').Select(field => field.Split('=', 2)).Where(field => field.Length == 2).DistinctBy(field => field[0].Trim()).ToDictionary(field => field[0].Trim(), field => field[1]);
        if (!fields.TryGetValue("addr", out var address) || !address.Trim().Equals(sender, StringComparison.OrdinalIgnoreCase) || !fields.TryGetValue("keydata", out var data))
        {
            return null;
        }

        var text = string.Concat(data.Where(character => !char.IsWhiteSpace(character)));
        var buffer = new byte[text.Length];
        return Convert.TryFromBase64String(text, buffer, out var length)
            ? ReadPublic(buffer.AsMemory(0, length)).FirstOrDefault(key => key.Kind == KeyKinds.OpenPgp && key.Addresses.Contains(sender.ToLowerInvariant())) : null;
    }

    public string? WriteAutocrypt(ReadOnlyMemory<byte> publicData, string address, DateTimeOffset now) => ExportForHeader(publicData, address, now) is { } data

        // In pieces, because a line of a header has at most 998 characters and can be divided at a space only.
        ? $"addr={address.ToLowerInvariant()}; prefer-encrypt=mutual; keydata= {string.Join(' ', Convert.ToBase64String(data).Chunk(72).Select(piece => new string(piece)))}" : null;

    private static byte[]? ExportForHeader(ReadOnlyMemory<byte> publicData, string address, DateTimeOffset now)
    {
        try
        {
            var ring = new PgpPublicKeyRing(publicData.ToArray());
            return PgpKeys.FindEncryptionKey(ring, now) is { IsMasterKey: false } key && PgpKeys.UsersOf(ring.GetPublicKey()).FirstOrDefault(user => user.Contains(address, StringComparison.OrdinalIgnoreCase)) is { } user
                ? AutocryptKey.Export(ring, user, key.GetFingerprint(), now) : null;
        }
        catch (Exception exception) when (Broken.Matches(exception))
        {
            return null;
        }
    }

    public byte[] Protect(ReadOnlySpan<byte> secret, string passphrase)
    {
        var result = new byte[HeadSize + secret.Length];
        result[0] = Version;
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(1), Rounds);
        var (salt, nonce, tag, cipher) = Divide(result);
        RandomNumberGenerator.Fill(salt.Span);
        RandomNumberGenerator.Fill(nonce.Span);
        var key = Derive(passphrase, salt.Span, Rounds);
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(nonce.Span, secret, cipher.Span, tag.Span);
            return result;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public byte[]? TryOpen(ReadOnlySpan<byte> protectedSecret, string passphrase)
    {
        if (protectedSecret.Length < HeadSize || protectedSecret[0] != Version || BinaryPrimitives.ReadInt32BigEndian(protectedSecret[1..]) is var rounds && rounds is < 1 or > MaxRounds)
        {
            return null;
        }

        var (salt, nonce, tag, cipher) = Divide(protectedSecret.ToArray());
        var key = Derive(passphrase, salt.Span, rounds);
        try
        {
            using var aes = new AesGcm(key, TagSize);
            var secret = new byte[cipher.Length];
            aes.Decrypt(nonce.Span, cipher.Span, tag.Span, secret);
            return secret;
        }
        catch (AuthenticationTagMismatchException)
        {
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static KeyPair[] Usable(IReadOnlyList<KeyPair> pairs) =>
        pairs.Where(pair => pair.Description.Addresses.Count > 0).ToArray() is { Length: > 0 } usable ? usable : throw new KeyException(pairs.Count == 0 ? KeyProblem.NoSecret : KeyProblem.Unusable);

    private static (Memory<byte> Salt, Memory<byte> Nonce, Memory<byte> Tag, Memory<byte> Cipher) Divide(byte[] data)
    {
        var rest = data.AsMemory(1 + sizeof(int));
        return (rest[..SaltSize], rest.Slice(SaltSize, NonceSize), rest.Slice(SaltSize + NonceSize, TagSize), rest[(SaltSize + NonceSize + TagSize)..]);
    }

    private static byte[] Derive(string passphrase, ReadOnlySpan<byte> salt, int rounds) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(passphrase.Normalize()), salt, rounds, HashAlgorithmName.SHA256, 32);

    private static byte[] Armour(ReadOnlySpan<byte> data)
    {
        using var target = new MemoryStream();
        using (var armoured = new ArmoredOutputStream(target))
        {
            armoured.Write(data);
        }

        return target.ToArray();
    }
}
