using System.Globalization;
using Cowlook.Core.Cryptography;
using MimeKit;
using MimeKit.Cryptography;
using Org.BouncyCastle.Bcpg.OpenPgp;

namespace Cowlook.Cryptography.OpenPgp;

/// <summary>Opens and closes messages with OpenPGP, as RFC 3156 describes it. Old programs that put everything into the text are understood too.</summary>
internal static class PgpProtection
{
    public static async Task<IReadOnlyList<MessageSignature>> VerifyAsync(MultipartSigned signed, PgpRing ring, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            return Judge(await signed.VerifyAsync(ring, cancellationToken), now);
        }
        catch (Exception exception) when (!ring.HasLookupFailed && Broken.Matches(exception))
        {
            return [new(SignatureState.Unreadable, KeyKinds.OpenPgp, null, null, false, null)];
        }
    }

    public static async Task<Layer> DecryptAsync(MultipartEncrypted encrypted, PgpRing ring, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // The first part only says that the second one is encrypted.
        if (encrypted.Count < 2 || encrypted[1] is not MimePart { Content: { } content })
        {
            return new(EncryptionState.Failed, null, []);
        }

        using var data = new MemoryStream();
        await content.DecodeToAsync(data, cancellationToken);
        return await DecryptAsync(data, ring, now, async (clear, token) => await new MimeParser(clear, MimeFormat.Entity).ParseEntityAsync(token), cancellationToken);
    }

    /// <summary>Reads a text that is a single OpenPGP block. Text around it could pretend to belong to it, so there must be none.</summary>
    /// <returns>No layer if the text is something else.</returns>
    public static async Task<(Layer? Layer, bool WasEncrypted)> OpenTextAsync(TextPart part, PgpRing ring, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (part.Content is not { } content)
        {
            return (null, false);
        }

        using var decoded = new MemoryStream();
        await content.DecodeToAsync(decoded, cancellationToken);
        if (decoded.Length > ProtectionLimits.MaxInlineText)
        {
            return (null, false);
        }

        decoded.Position = 0;
        using var document = await OpenPgpDocument.ScanAsync(decoded, new OpenPgpScanOptions { MaxBlocks = 2, MaxDecodedBytes = ProtectionLimits.MaxInlineText }, cancellationToken);
        if (document.Count != 1 || document[0] is not { Status: OpenPgpBlockStatus.Complete, Kind: OpenPgpBlockKind.Message or OpenPgpBlockKind.SignedMessage } block
            || !IsAlone(decoded.GetBuffer().AsSpan(0, (int)decoded.Length), block))
        {
            return (null, false);
        }

        if (block.Kind == OpenPgpBlockKind.Message)
        {
            await using var data = block.OpenRead();
            using var copy = new MemoryStream();
            await data.CopyToAsync(copy, cancellationToken);
            return (await DecryptAsync(copy, ring, now, (clear, _) => Task.FromResult<MimeEntity>(CreateText(clear, part)), cancellationToken), true);
        }

        using var text = new LimitedStream(ProtectionLimits.MaxInlineText);
        try
        {
            var signatures = await block.VerifyToAsync(ring, text, cancellationToken);
            return (new(EncryptionState.None, CreateText(text.ToReadable(), part), Judge(signatures, now)), false);
        }
        catch (Exception exception) when (!ring.HasLookupFailed && Broken.Matches(exception))
        {
            return (null, false);
        }
    }

    public static async Task<MimeEntity> SealAsync(MimeEntity body, OwnKey? signer, IReadOnlyList<ReadOnlyMemory<byte>> recipients, DateTimeOffset now, CancellationToken cancellationToken)
    {
        using var ring = new PgpRing(new(signer is null ? [] : [signer], (_, _) => Task.FromResult<byte[]?>(null)));
        PgpSecretKey? key = null;
        if (signer is not null)
        {
            var secret = new PgpSecretKeyRing(signer.Secret ?? throw new KeyException(KeyProblem.NoSecret));
            key = PgpKeys.FindSigningKey(new(signer.PublicData.ToArray()), now) is { } wanted && secret.GetSecretKey(wanted.KeyId) is { IsPrivateKeyEmpty: false } found
                ? found : throw new KeyException(KeyProblem.Unusable);
        }

        if (recipients.Count == 0)
        {
            return await MultipartSigned.CreateAsync(ring, key ?? throw new KeyException(KeyProblem.NoSecret), DigestAlgorithm.Sha512, body, cancellationToken);
        }

        PgpPublicKey[] targets = [.. recipients.Select(data => PgpKeys.FindEncryptionKey(new(data.ToArray()), now) ?? throw new KeyException(KeyProblem.Unusable))];
        return key is null
            ? await MultipartEncrypted.EncryptAsync(ring, EncryptionAlgorithm.Aes256, targets, body, cancellationToken)
            : await MultipartEncrypted.SignAndEncryptAsync(ring, key, DigestAlgorithm.Sha512, EncryptionAlgorithm.Aes256, targets, body, cancellationToken);
    }

    private static async Task<Layer> DecryptAsync(MemoryStream data, PgpRing ring, DateTimeOffset now, Func<Stream, CancellationToken, Task<MimeEntity>> read, CancellationToken cancellationToken)
    {
        data.Position = 0;
        using var clear = new LimitedStream(ProtectionLimits.MaxMessage);
        try
        {
            var signatures = await ring.DecryptToAsync(data, clear, cancellationToken);
            return new(EncryptionState.Opened, await read(clear.ToReadable(), cancellationToken), signatures is null ? [] : Judge(signatures, now));
        }
        catch (PrivateKeyNotFoundException)
        {
            return new(ring.Missing.Count > 0 ? EncryptionState.Locked : EncryptionState.NoKey, null, []);
        }
        catch (Exception exception) when (!ring.HasLookupFailed && (Broken.Matches(exception) || exception is UnauthorizedAccessException))
        {
            return new(EncryptionState.Failed, null, []);
        }
    }

    private static MessageSignature[] Judge(DigitalSignatureCollection signatures, DateTimeOffset now) => [.. signatures.OfType<OpenPgpDigitalSignature>().Select(signature =>
    {
        var signedAt = signature.CreationDate == default ? (DateTimeOffset?)null : new(DateTime.SpecifyKind(signature.CreationDate, DateTimeKind.Utc));
        var keyId = signature.IssuerKeyId?.ToString("X16", CultureInfo.InvariantCulture);
        if (signature.SignerCertificate is not OpenPgpDigitalCertificate certificate)
        {
            return new MessageSignature(SignatureState.UnknownKey, KeyKinds.OpenPgp, null, keyId, false, signedAt);
        }

        SignatureState state;
        try
        {
            state = !signature.Verify() ? SignatureState.Altered
                : PgpKeys.IsUsable(certificate.KeyRing, certificate.PublicKey, signedAt ?? now) ? SignatureState.Valid : SignatureState.Expired;
        }
        catch (DigitalSignatureVerifyException)
        {
            state = SignatureState.Unreadable;
        }

        return new(state, KeyKinds.OpenPgp, PgpKeys.Describe(certificate.KeyRing, now), keyId, false, signedAt);
    })];

    private static bool IsAlone(ReadOnlySpan<byte> text, OpenPgpBlock block) =>
        text[..(int)block.Offset].Trim(" \t\r\n"u8).IsEmpty && text[(int)(block.Offset + block.Length)..].Trim(" \t\r\n"u8).IsEmpty;

    private static TextPart CreateText(Stream clear, TextPart original)
    {
        // Programs that write such texts say nothing about the character set. Those of today use UTF-8.
        var part = new TextPart("plain") { Content = new MimeContent(clear), ContentTransferEncoding = ContentEncoding.Base64 };
        part.ContentType.Charset = original.ContentType.Charset is { Length: > 0 } charset && !charset.Equals("us-ascii", StringComparison.OrdinalIgnoreCase) ? charset : "utf-8";
        return part;
    }
}
