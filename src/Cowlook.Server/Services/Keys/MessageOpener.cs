using Cowlook.Contracts;
using Cowlook.Core.Cryptography;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Keys;

/// <summary>Turns a message as it came into one that can be read, and says what is to be thought of its signature.</summary>
internal sealed class MessageOpener(IMessageProtector protector, IKeyService keys, IKeyRepository stored)
{
    /// <param name="message">Belongs to the result afterwards.</param>
    public async Task<(Stream Readable, OpenedMessage Opened)> OpenAsync(PrincipalScope scope, Stream message, CancellationToken cancellationToken)
    {
        try
        {
            // Decrypted text stays in memory and never reaches the cache on the disk.
            var readable = new MemoryStream();
            var opened = await protector.OpenAsync(message, await keys.OpenRingAsync(scope, cancellationToken), readable, cancellationToken);
            if (opened.HasNewContent)
            {
                await message.DisposeAsync();
                message = readable;
            }

            message.Position = 0;
            return (message, opened);
        }
        catch
        {
            await message.DisposeAsync();
            throw;
        }
    }

    /// <returns>Null for an ordinary message.</returns>
    public async Task<MessageProtection?> DescribeAsync(PrincipalScope scope, OpenedMessage opened, string? sender, CancellationToken cancellationToken)
    {
        if (opened.Kind is not { } kind)
        {
            return null;
        }

        var known = opened.Signatures.Count == 0 ? [] : await stored.ListAsync(scope, cancellationToken);
        return new(kind, ToName(opened.Encryption), [.. opened.Signatures.Select(signature =>
        {
            var key = signature.Signer;
            var isVouched = signature.IsTrusted || known.Any(other => other.Fingerprint == key?.Fingerprint && (other.IsConfirmed || other.ProtectedSecret is not null));
            var verdict = signature.State != SignatureState.Valid ? ToName(signature.State)
                : sender is null || key?.Addresses.Contains(sender.ToLowerInvariant()) != true ? "otherAddress" : isVouched ? "confirmed" : "unconfirmed";
            return new SignatureNotice(verdict, key?.Name, key is { Addresses: [var address, ..] } ? address : null, key?.Issuer, key?.Fingerprint ?? signature.KeyId, signature.SignedAt);
        })], opened.KeyIds, opened.Subject);
    }

    public async Task<bool> KnowsAllAsync(PrincipalScope scope, IReadOnlyList<KeyDescription> offered, CancellationToken cancellationToken)
    {
        var known = (await stored.ListAsync(scope, cancellationToken)).Select(key => key.Fingerprint).ToHashSet(StringComparer.Ordinal);
        return offered.All(key => known.Contains(key.Fingerprint));
    }

    private static string ToName<T>(T value)
        where T : struct, Enum
    {
        var name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}
