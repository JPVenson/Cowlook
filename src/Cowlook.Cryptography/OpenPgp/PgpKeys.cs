using System.Text;
using Cowlook.Core.Cryptography;
using MimeKit;
using Org.BouncyCastle.Bcpg;
using Org.BouncyCastle.Bcpg.OpenPgp;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Security;
using KeyException = Cowlook.Core.Cryptography.KeyException;

namespace Cowlook.Cryptography.OpenPgp;

/// <summary>
/// Reads and makes OpenPGP keys. A key ring is a heap of packets anybody can put together, so nothing in it counts that the main key has not
/// signed: neither an address nor another key.
/// </summary>
internal static class PgpKeys
{
    /// <summary>Feature of RFC 9580, 5.2.3.32: encrypted data is protected against changes.</summary>
    private const byte ModificationDetection = 1;

    /// <summary>Coded as RFC 9580, 3.7.1.3 says: 16 MiB are hashed, which nobody notices once.</summary>
    private const int PasswordRounds = 224;

    private static readonly char[] NoPassword = [];

    public static IReadOnlyList<PgpSecretKeyRing> ReadSecretRings(ReadOnlyMemory<byte> file) =>
        Read(file, stream => new PgpSecretKeyRingBundle(stream).GetKeyRings());

    public static IReadOnlyList<PgpPublicKeyRing> ReadPublicRings(ReadOnlyMemory<byte> file) =>
        Read(file, stream => new PgpPublicKeyRingBundle(stream).GetKeyRings());

    /// <summary>Takes the password off, because the whole ring is protected in another way here.</summary>
    /// <exception cref="KeyException"/>
    public static PgpSecretKeyRing RemovePassword(PgpSecretKeyRing ring, string password)
    {
        var random = new SecureRandom();
        var result = ring;
        foreach (var key in ring.GetSecretKeys())
        {
            // The secret half of the main key may be kept somewhere else, as some careful people do.
            if (!key.IsPrivateKeyEmpty)
            {
                result = PgpSecretKeyRing.InsertSecretKey(result, Change(key, password, NoPassword, SymmetricKeyAlgorithmTag.Null, random));
            }
        }

        return result;
    }

    /// <summary>
    /// Writes the ring for another program, under a password. The library damages a key that had no password before, so the packets are
    /// encrypted here as RFC 9580, 5.5.3 describes it: AES with a hash that shows a wrong password.
    /// </summary>
    public static byte[] Protect(PgpSecretKeyRing ring, string password)
    {
        var random = new SecureRandom();
        using var target = new MemoryStream();
        using var output = new BcpgOutputStream(target);
        foreach (var key in ring.GetSecretKeys())
        {
            using var source = new MemoryStream(key.GetEncoded());
            using var packets = new BcpgInputStream(source);
            var secret = (SecretKeyPacket)packets.ReadPacket();
            (key.IsPrivateKeyEmpty ? secret : Encrypt(secret, password, random)).Encode(output);
            while (packets.ReadPacket() is ContainedPacket packet)
            {
                packet.Encode(output);
            }
        }

        output.Flush();
        return target.ToArray();
    }

    /// <summary>The library reads names as Latin-1, although they are UTF-8.</summary>
    public static IReadOnlyList<string> UsersOf(PgpPublicKey key) => [.. key.GetRawUserIds().Select(Encoding.UTF8.GetString)];

    public static PgpPublicKeyRing PublicHalfOf(PgpSecretKeyRing ring)
    {
        using var stream = new MemoryStream();
        foreach (var key in ring.GetPublicKeys())
        {
            key.Encode(stream);
        }

        return new(stream.ToArray());
    }

    public static KeyDescription Describe(PgpPublicKeyRing ring, DateTimeOffset now)
    {
        var primary = ring.GetPublicKey();
        var users = UsersOf(primary).Where(id => FindCertification(primary, id) is not null).ToArray();
        var mailboxes = users.Select(Parse).OfType<MailboxAddress>().ToArray();
        var ends = ExpiryOf(primary, users);
        return new(KeyKinds.OpenPgp, FingerprintOf(primary), mailboxes.Select(mailbox => mailbox.Name).FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)) ?? mailboxes.FirstOrDefault()?.Address ?? users.FirstOrDefault() ?? "",
            [.. mailboxes.Select(mailbox => mailbox.Address.ToLowerInvariant()).Distinct(StringComparer.Ordinal)], AlgorithmOf(primary), Issuer: null,
            new(DateTime.SpecifyKind(primary.CreationTime, DateTimeKind.Utc)), ends, FindSigningKey(ring, now) is not null, FindEncryptionKey(ring, now) is not null, ring.GetEncoded(),
            [.. ring.GetPublicKeys().Where(key => key.IsMasterKey || FindBinding(primary, key) is not null).Select(key => key.KeyId)]);
    }

    public static string FingerprintOf(PgpPublicKey key) => Convert.ToHexString(key.GetFingerprint());

    public static bool IsUsable(PgpPublicKeyRing ring, PgpPublicKey key, DateTimeOffset now)
    {
        var primary = ring.GetPublicKey();
        return IsAlive(primary, UsersOf(primary).Select(user => FindCertification(primary, user)).OfType<PgpSignature>().MaxBy(signature => signature.CreationTime))
            && (key.IsMasterKey || IsAlive(key, FindBinding(primary, key)));

        // The signature says for how long. Only one that was checked counts, because anybody can add packets to a ring.
        bool IsAlive(PgpPublicKey candidate, PgpSignature? claim) => claim is not null && !candidate.HasRevocation()
            && ((claim.GetHashedSubPackets()?.GetKeyExpirationTime() ?? 0) is var seconds && (seconds <= 0 || candidate.CreationTime.AddSeconds(seconds) > now.UtcDateTime));
    }

    /// <summary>The newest key that may be used to encrypt mail.</summary>
    public static PgpPublicKey? FindEncryptionKey(PgpPublicKeyRing ring, DateTimeOffset now) => ring.GetPublicKeys()
        .Where(key => key.IsEncryptionKey && IsUsable(ring, key, now) && FlagsOf(ring, key) is var flags && (flags is null || (flags & (PgpKeyFlags.CanEncryptCommunications | PgpKeyFlags.CanEncryptStorage)) != 0))
        .OrderBy(key => key.IsMasterKey).ThenByDescending(key => key.CreationTime).FirstOrDefault();

    /// <summary>The newest key that may sign.</summary>
    public static PgpPublicKey? FindSigningKey(PgpPublicKeyRing ring, DateTimeOffset now) => ring.GetPublicKeys()
        .Where(key => CanSign(key.Algorithm) && IsUsable(ring, key, now) && FlagsOf(ring, key) is var flags && (flags is null ? key.IsMasterKey : (flags & PgpKeyFlags.CanSign) != 0))
        .OrderBy(key => key.IsMasterKey).ThenByDescending(key => key.CreationTime).FirstOrDefault();

    /// <summary>An address with a key on the curve 25519 for signing and another one for encryption, as current programs make them.</summary>
    public static PgpSecretKeyRing Create(string name, string address, DateTimeOffset now, DateTimeOffset? expiresAt)
    {
        var random = new SecureRandom();
        var created = now.UtcDateTime;
        var signing = new Ed25519KeyPairGenerator();
        signing.Init(new Ed25519KeyGenerationParameters(random));
        var encryption = new X25519KeyPairGenerator();
        encryption.Init(new X25519KeyGenerationParameters(random));

        var main = Describe(PgpKeyFlags.CanCertify | PgpKeyFlags.CanSign);
        main.SetPreferredSymmetricAlgorithms(false, [(int)SymmetricKeyAlgorithmTag.Aes256, (int)SymmetricKeyAlgorithmTag.Aes192, (int)SymmetricKeyAlgorithmTag.Aes128]);
        main.SetPreferredHashAlgorithms(false, [(int)HashAlgorithmTag.Sha512, (int)HashAlgorithmTag.Sha384, (int)HashAlgorithmTag.Sha256]);
        main.SetPreferredCompressionAlgorithms(false, [(int)CompressionAlgorithmTag.ZLib, (int)CompressionAlgorithmTag.Zip]);
        main.SetFeature(false, ModificationDetection);
        var generator = new PgpKeyRingGenerator(PgpSignature.PositiveCertification, new(PublicKeyAlgorithmTag.EdDsa_Legacy, signing.GenerateKeyPair(), created),
            CleanName(name) is { Length: > 0 } clean ? $"{clean} <{address}>" : address, SymmetricKeyAlgorithmTag.Null, HashAlgorithmTag.Sha256, NoPassword, true, main.Generate(), null, random);
        generator.AddSubKey(new(PublicKeyAlgorithmTag.ECDH, encryption.GenerateKeyPair(), created), Describe(PgpKeyFlags.CanEncryptCommunications | PgpKeyFlags.CanEncryptStorage).Generate(), null, HashAlgorithmTag.Sha256);

        // Read once more, so that it is what every other program sees.
        return new(generator.GenerateSecretKeyRing().GetEncoded());

        PgpSignatureSubpacketGenerator Describe(int flags)
        {
            var packets = new PgpSignatureSubpacketGenerator();
            packets.SetKeyFlags(false, flags);
            if (expiresAt is { } end)
            {
                packets.SetKeyExpirationTime(false, (long)(end - now).TotalSeconds);
            }

            return packets;
        }
    }

    /// <summary>The name stands before the address without quotation marks, so what would end it has to go. An address is no name.</summary>
    private static string CleanName(string name) => name.Contains('@') ? "" : string.Concat(name.Where(character => !char.IsControl(character) && character is not ('<' or '>' or '"'))).Trim();

    private static SecretKeyPacket Encrypt(SecretKeyPacket packet, string password, SecureRandom random)
    {
        // Without a password the secret numbers are followed by a sum of two bytes, with one by a hash.
        var data = packet.GetSecretKeyData()[..^2];
        var (salt, start) = (SecureRandom.GetNextBytes(random, 8), SecureRandom.GetNextBytes(random, 16));
        var derivation = new S2k(HashAlgorithmTag.Sha256, salt, PasswordRounds);
        var cipher = CipherUtilities.GetCipher("AES/CFB/NoPadding");
        cipher.Init(true, new ParametersWithIV(PgpUtilities.MakeKeyFromPassPhraseUtf8(SymmetricKeyAlgorithmTag.Aes256, derivation, password.ToCharArray()), start));
        byte[] clear = [.. data, .. DigestUtilities.CalculateDigest("SHA-1", data)];
        byte[] closed = cipher.DoFinal(clear);
        return packet is SecretSubkeyPacket
            ? new SecretSubkeyPacket(packet.PublicKeyPacket, SymmetricKeyAlgorithmTag.Aes256, SecretKeyPacket.UsageSha1, derivation, start, closed)
            : new SecretKeyPacket(packet.PublicKeyPacket, SymmetricKeyAlgorithmTag.Aes256, SecretKeyPacket.UsageSha1, derivation, start, closed);
    }

    private static bool CanSign(PublicKeyAlgorithmTag algorithm) => algorithm is PublicKeyAlgorithmTag.RsaGeneral or PublicKeyAlgorithmTag.RsaSign or PublicKeyAlgorithmTag.Dsa
        or PublicKeyAlgorithmTag.ECDsa or PublicKeyAlgorithmTag.EdDsa_Legacy or PublicKeyAlgorithmTag.Ed25519 or PublicKeyAlgorithmTag.Ed448;

    private static string AlgorithmOf(PgpPublicKey key) => key.Algorithm switch
    {
        PublicKeyAlgorithmTag.RsaGeneral or PublicKeyAlgorithmTag.RsaSign => $"RSA {key.BitStrength}",
        PublicKeyAlgorithmTag.EdDsa_Legacy or PublicKeyAlgorithmTag.Ed25519 => "Ed25519",
        PublicKeyAlgorithmTag.Dsa => $"DSA {key.BitStrength}",
        PublicKeyAlgorithmTag.ECDsa => $"ECDSA {key.BitStrength}",
        var other => other.ToString()
    };

    private static DateTimeOffset? ExpiryOf(PgpPublicKey primary, string[] users)
    {
        var seconds = users.Select(user => FindCertification(primary, user)!.GetHashedSubPackets()?.GetKeyExpirationTime() ?? 0).FirstOrDefault();
        return seconds > 0 ? new DateTimeOffset(DateTime.SpecifyKind(primary.CreationTime, DateTimeKind.Utc)).AddSeconds(seconds) : null;
    }

    /// <summary>What the key may be used for, or null if it does not say.</summary>
    private static int? FlagsOf(PgpPublicKeyRing ring, PgpPublicKey key)
    {
        var primary = ring.GetPublicKey();
        var signature = key.IsMasterKey ? UsersOf(primary).Select(user => FindCertification(primary, user)).FirstOrDefault(found => found is not null) : FindBinding(primary, key);
        return signature?.GetHashedSubPackets() is { } packets && packets.HasSubpacket(SignatureSubpacketTag.KeyFlags) ? packets.GetKeyFlags() : null;
    }

    /// <summary>The newest signature with which the key claims a name for itself.</summary>
    private static PgpSignature? FindCertification(PgpPublicKey primary, string user) => primary.GetSignaturesForId(user)?
        .Where(signature => signature.IsCertification() && signature.KeyId == primary.KeyId && Holds(signature, () => signature.VerifyCertification(user, primary), primary))
        .MaxBy(signature => signature.CreationTime);

    /// <summary>The newest signature with which the main key claims another one. A key that signs has to agree to that.</summary>
    private static PgpSignature? FindBinding(PgpPublicKey primary, PgpPublicKey key) => key.GetSignaturesOfType(PgpSignature.SubkeyBinding)
        .Where(signature => signature.KeyId == primary.KeyId && Holds(signature, () => signature.VerifyCertification(primary, key), primary) && Agrees(signature, primary, key))
        .MaxBy(signature => signature.CreationTime);

    private static bool Agrees(PgpSignature binding, PgpPublicKey primary, PgpPublicKey key)
    {
        if (binding.GetHashedSubPackets() is not { } packets || !packets.HasSubpacket(SignatureSubpacketTag.KeyFlags) || (packets.GetKeyFlags() & PgpKeyFlags.CanSign) == 0)
        {
            return true;
        }

        return new[] { packets, binding.GetUnhashedSubPackets() }.OfType<PgpSignatureSubpacketVector>().Select(vector => vector.GetEmbeddedSignatures())
            .SelectMany(list => Enumerable.Range(0, list.Count).Select(index => list[index]))
            .Any(back => back.SignatureType == PgpSignature.PrimaryKeyBinding && Holds(back, () => back.VerifyCertification(primary, key), key));
    }

    private static bool Holds(PgpSignature signature, Func<bool> verify, PgpPublicKey signer)
    {
        try
        {
            signature.InitVerify(signer);
            return verify();
        }
        catch (Exception exception) when (Broken.Matches(exception))
        {
            return false;
        }
    }

    private static MailboxAddress? Parse(string user) =>
        MailboxAddress.TryParse(user, out var mailbox) && mailbox.Address.Contains('@') ? mailbox : null;

    private static PgpSecretKey Change(PgpSecretKey key, string from, char[] to, SymmetricKeyAlgorithmTag algorithm, SecureRandom random)
    {
        try
        {
            return PgpSecretKey.CopyWithNewPasswordUtf8(key, from.ToCharArray(), to, algorithm, random);
        }
        catch (Exception exception) when (Broken.Matches(exception))
        {
            throw new KeyException(KeyProblem.WrongPassword, exception);
        }
    }

    private static T[] Read<T>(ReadOnlyMemory<byte> file, Func<Stream, IEnumerable<T>> read)
    {
        try
        {
            using var source = new MemoryStream(file.ToArray());
            using var decoded = PgpUtilities.GetDecoderStream(source);
            return [.. read(decoded)];
        }
        catch (Exception exception) when (Broken.Matches(exception))
        {
            return [];
        }
    }
}
