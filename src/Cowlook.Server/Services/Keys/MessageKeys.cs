using Cowlook.Core.Cryptography;
using Cowlook.Core.Rendering;

namespace Cowlook.Server.Services.Keys;

/// <summary>Finds the keys a message brings along for its sender: in its signature, as a file, and in the header <c>Autocrypt</c>.</summary>
internal sealed class MessageKeys(IKeyLibrary library, IMessageReader reader)
{
    private const int MaxFile = 256 * 1024;

    /// <param name="readable">The message as it can be read.</param>
    /// <param name="headers">Of the message as it came.</param>
    public async Task<IReadOnlyList<KeyDescription>> FindAsync(Stream readable, OpenedMessage opened, IReadOnlyDictionary<string, string> headers, string? sender, CancellationToken cancellationToken)
    {
        if (sender is null)
        {
            return [];
        }

        var found = opened.Signatures.Where(signature => signature is { Kind: KeyKinds.SecureMime, State: SignatureState.Valid }).Select(signature => signature.Signer).OfType<KeyDescription>().ToList();
        foreach (var file in reader.Read(readable).Attachments.Where(attachment => attachment.MediaType == "application/pgp-keys" && attachment.Size <= MaxFile))
        {
            if (reader.OpenPart(readable, file.PartId) is { } part)
            {
                await using (part)
                {
                    using var content = new MemoryStream();
                    await part.CopyToAsync(content, cancellationToken);
                    found.AddRange(library.ReadPublic(content.ToArray()));
                }
            }
        }

        if (headers.GetValueOrDefault("autocrypt") is { } header && library.ReadAutocrypt(header, sender) is { } announced)
        {
            found.Add(announced);
        }

        // Somebody could send the key of another person along, so only one for the own address is offered.
        return [.. found.Where(key => key.Addresses.Contains(sender.ToLowerInvariant())).DistinctBy(key => key.Fingerprint)];
    }
}
