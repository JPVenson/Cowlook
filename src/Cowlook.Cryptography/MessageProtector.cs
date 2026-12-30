using Cowlook.Core.Cryptography;
using Cowlook.Cryptography.OpenPgp;
using Cowlook.Cryptography.SecureMime;
using MimeKit;
using MimeKit.Cryptography;

namespace Cowlook.Cryptography;

internal sealed class MessageProtector(TrustedAuthorities authorities, TimeProvider clock) : IMessageProtector
{
    private static readonly ParserOptions Parsing = CreateOptions();

    public async Task<OpenedMessage> OpenAsync(Stream message, KeyRing keys, Stream readable, CancellationToken cancellationToken)
    {
        message.Position = 0;
        if (!await MayBeProtectedAsync(message, cancellationToken))
        {
            return OpenedMessage.Ordinary;
        }

        message.Position = 0;
        MimeMessage parsed;
        try
        {
            parsed = await new MimeParser(Parsing, message, MimeFormat.Entity).ParseMessageAsync(cancellationToken);
        }
        catch (FormatException)
        {
            return OpenedMessage.Ordinary;
        }

        using (parsed)
        {
            var now = clock.GetUtcNow();
            using var pgp = new PgpRing(keys);
            using var certificates = new CertificateRing(keys, authorities.Anchors);
            var entity = parsed.Body;
            var signatures = new List<MessageSignature>();
            var (kind, encryption, hasNewContent, subject) = ((string?)null, EncryptionState.None, false, (string?)null);
            for (var layers = 0; layers < ProtectionLimits.MaxLayers && entity is not null; layers++)
            {
                if (entity is MultipartSigned { Count: 2 } signed)
                {
                    var isPgp = signed[1] is ApplicationPgpSignature || signed.ContentType.Parameters["protocol"]?.Contains("pgp", StringComparison.OrdinalIgnoreCase) == true;
                    kind ??= isPgp ? KeyKinds.OpenPgp : KeyKinds.SecureMime;
                    signatures.AddRange(isPgp ? await PgpProtection.VerifyAsync(signed, pgp, now, cancellationToken) : await CertificateProtection.VerifyAsync(signed, certificates, now, cancellationToken));
                    entity = signed[0];
                    subject ??= ProtectedHeader.ReadSubject(entity);
                    continue;
                }

                (Layer? layer, bool wasEncrypted) = entity switch
                {
                    MultipartEncrypted encrypted => (await PgpProtection.DecryptAsync(encrypted, pgp, now, cancellationToken), true),
                    ApplicationPkcs7Mime part => (await CertificateProtection.OpenAsync(part, certificates, now, cancellationToken), part.SecureMimeType != SecureMimeType.SignedData),
                    TextPart text when layers == 0 && text.IsPlain => await PgpProtection.OpenTextAsync(text, pgp, now, cancellationToken),
                    _ => (null, false)
                };
                if (layer is null)
                {
                    break;
                }

                kind ??= entity is ApplicationPkcs7Mime ? KeyKinds.SecureMime : KeyKinds.OpenPgp;
                encryption = wasEncrypted ? layer.Encryption : encryption;
                signatures.AddRange(layer.Signatures);
                if (layer.Content is null)
                {
                    // What was opened so far says nothing without what is in it.
                    return new(kind, encryption, signatures, false, [.. pgp.Missing, .. certificates.Missing]);
                }

                (entity, hasNewContent) = (layer.Content, true);
                subject = ProtectedHeader.ReadSubject(entity) ?? subject;
            }

            // Only what differs from what everybody could see is worth a word.
            subject = subject == parsed.Subject ? null : subject;
            if (hasNewContent && entity is not null)
            {
                ProtectedHeader.Restore(parsed, entity, subject);
                parsed.Body = entity;
                await parsed.WriteToAsync(readable, cancellationToken);
            }

            return new(kind, encryption, signatures, hasNewContent, [], subject);
        }
    }

    public async Task SealAsync(Stream message, SealOptions options, Stream target, CancellationToken cancellationToken)
    {
        message.Position = 0;
        using var parsed = await new MimeParser(Parsing, message, MimeFormat.Entity).ParseMessageAsync(cancellationToken);
        var body = parsed.Body ?? throw new KeyException(KeyProblem.Unusable);
        try
        {
            // The certificates are for programs that mostly do not know a protected header. Those for OpenPGP do.
            var isEncrypted = options.Recipients.Count > 0;
            ProtectedHeader.Protect(parsed, body, isEncrypted, isEncrypted && options.HidesSubject, showsInText: options.Kind == KeyKinds.SecureMime);
            parsed.Body = options.Kind == KeyKinds.OpenPgp
                ? await PgpProtection.SealAsync(body, options.Signer, options.Recipients, clock.GetUtcNow(), cancellationToken)
                : await CertificateProtection.SealAsync(body, options.Signer, options.Recipients, clock.GetUtcNow(), cancellationToken);
        }
        catch (Exception exception) when (Broken.Matches(exception))
        {
            throw new KeyException(KeyProblem.Unusable, exception);
        }

        if (options.Autocrypt is { } autocrypt)
        {
            parsed.Headers.Add("Autocrypt", autocrypt);
        }

        var format = FormatOptions.Default.Clone();
        format.NewLineFormat = NewLineFormat.Dos;
        await parsed.WriteToAsync(format, target, cancellationToken);
    }

    /// <summary>Most mail is ordinary, and reading a large message as a whole costs a lot. The header tells.</summary>
    private static async Task<bool> MayBeProtectedAsync(Stream message, CancellationToken cancellationToken)
    {
        HeaderList headers;
        try
        {
            headers = await new MimeParser(Parsing, message, MimeFormat.Entity).ParseHeadersAsync(cancellationToken);
        }
        catch (FormatException)
        {
            return false;
        }

        var type = headers[HeaderId.ContentType] is { } value && ContentType.TryParse(value, out var parsed) ? parsed : new("text", "plain");
        return type.IsMimeType("multipart", "signed") || type.IsMimeType("multipart", "encrypted") || type.IsMimeType("application", "pkcs7-mime") || type.IsMimeType("application", "x-pkcs7-mime")
            || (type.IsMimeType("text", "plain") && message.Length <= ProtectionLimits.MaxInlineText);
    }

    private static ParserOptions CreateOptions()
    {
        // Without this the library takes signed and encrypted parts for ordinary ones.
        CryptographyModule.Initialize();
        var options = ParserOptions.Default.Clone();
        options.MaxMimeDepth = 64;
        return options;
    }
}
