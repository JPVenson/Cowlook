using Cowlook.Core.Cryptography;
using MimeKit;
using MimeKit.Cryptography;
using Org.BouncyCastle.Pkix;
using Org.BouncyCastle.X509;

namespace Cowlook.Cryptography.SecureMime;

/// <summary>Opens and closes messages with S/MIME (RFC 8551).</summary>
internal static class CertificateProtection
{
    public static async Task<IReadOnlyList<MessageSignature>> VerifyAsync(MultipartSigned signed, CertificateRing ring, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            return Judge(await signed.VerifyAsync(ring, cancellationToken), now);
        }
        catch (Exception exception) when (Broken.Matches(exception))
        {
            return [Unreadable];
        }
    }

    /// <summary>Opens a message whose text lies inside of the signature or of the encryption.</summary>
    public static async Task<Layer> OpenAsync(ApplicationPkcs7Mime part, CertificateRing ring, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (part.Content is not { } content)
        {
            return new(EncryptionState.Failed, null, []);
        }

        if (part.SecureMimeType == SecureMimeType.SignedData)
        {
            try
            {
                return new(EncryptionState.None, null, []) { Signatures = Judge(part.Verify(ring, out var inner, cancellationToken), now), Content = inner };
            }
            catch (Exception exception) when (Broken.Matches(exception))
            {
                return new(EncryptionState.None, null, [Unreadable]);
            }
        }

        using var data = new MemoryStream();
        await content.DecodeToAsync(data, cancellationToken);
        data.Position = 0;
        using var clear = new LimitedStream(ProtectionLimits.MaxMessage);
        try
        {
            await ring.DecryptToAsync(data, clear, cancellationToken);
            return new(EncryptionState.Opened, await new MimeParser(clear.ToReadable(), MimeFormat.Entity).ParseEntityAsync(cancellationToken), []);
        }
        catch (Exception exception) when (Broken.Matches(exception))
        {
            return new(ring.Missing.Count > 0 ? EncryptionState.Locked : ring.HasOpened ? EncryptionState.Failed : EncryptionState.NoKey, null, []);
        }
    }

    public static async Task<MimeEntity> SealAsync(MimeEntity body, OwnKey? signer, IReadOnlyList<ReadOnlyMemory<byte>> recipients, DateTimeOffset now, CancellationToken cancellationToken)
    {
        using var ring = new CertificateRing(new([], (_, _) => Task.FromResult<ReadOnlyMemory<byte>?>(null)), new HashSet<TrustAnchor>());
        if (signer is not null)
        {
            var chain = Certificates.Read(signer.PublicData);
            if (chain.Count == 0 || !Certificates.Describe(chain, now).CanSign)
            {
                throw new KeyException(KeyProblem.Unusable);
            }

            var secret = Certificates.ReadSecret(signer.Secret ?? throw new KeyException(KeyProblem.NoSecret));
            body = await MultipartSigned.CreateAsync(ring, new CmsSigner(chain, secret) { DigestAlgorithm = DigestAlgorithm.Sha256 }, body, cancellationToken);
        }

        if (recipients.Count == 0)
        {
            return signer is null ? throw new KeyException(KeyProblem.NoSecret) : body;
        }

        var targets = new CmsRecipientCollection();
        foreach (var certificate in recipients.Select(data => Certificates.Read(data)))
        {
            if (certificate.Count == 0 || !Certificates.Describe(certificate, now).CanEncrypt)
            {
                throw new KeyException(KeyProblem.Unusable);
            }

            // Without a word about it in the certificate the library would fall back to triple DES.
            targets.Add(new CmsRecipient(certificate[0]) { EncryptionAlgorithms = [EncryptionAlgorithm.Aes256] });
        }

        return await ApplicationPkcs7Mime.EncryptAsync(ring, targets, body, cancellationToken);
    }

    private static MessageSignature Unreadable { get; } = new(SignatureState.Unreadable, KeyKinds.SecureMime, null, null, false, null);

    private static MessageSignature[] Judge(DigitalSignatureCollection signatures, DateTimeOffset now) => [.. signatures.OfType<SecureMimeDigitalSignature>().Select(signature =>
    {
        var signedAt = signature.CreationDate == default ? (DateTimeOffset?)null : new(DateTime.SpecifyKind(signature.CreationDate, DateTimeKind.Utc));
        if (signature.SignerCertificate is not SecureMimeDigitalCertificate { Certificate: { } certificate })
        {
            return new MessageSignature(SignatureState.UnknownKey, KeyKinds.SecureMime, null, null, false, signedAt);
        }

        SignatureState state;
        try
        {
            state = !signature.Verify(verifySignatureOnly: true) ? SignatureState.Altered : certificate.IsValid((signedAt ?? now).UtcDateTime) ? SignatureState.Valid : SignatureState.Expired;
        }
        catch (DigitalSignatureVerifyException)
        {
            state = SignatureState.Altered;
        }

        IReadOnlyList<X509Certificate> chain = signature.Chain is { Certificates.Count: > 0 } path ? [.. path.Certificates] : [certificate];
        return new(state, KeyKinds.SecureMime, Certificates.Describe(chain, now), null,
            state == SignatureState.Valid && signature.Chain is not null && signature.ChainException is null && Certificates.IsForMail(certificate), signedAt);
    })];
}
