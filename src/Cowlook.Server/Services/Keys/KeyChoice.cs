using Cowlook.Core.Cryptography;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Keys;

/// <summary>Which keys a message from one sender to certain recipients would get.</summary>
/// <param name="Signer">The own key that signs, or null.</param>
/// <param name="Reader">The own key with which the sender can read the message later, or null.</param>
/// <param name="Recipients">The key of each recipient, or null where there is none.</param>
internal sealed record KeyChoice(string Kind, StoredKeyDto? Signer, StoredKeyDto? Reader, IReadOnlyList<(string Address, StoredKeyDto? Key)> Recipients)
{
    public IReadOnlyList<string> Missing => [.. Recipients.Where(entry => entry.Key is null).Select(entry => entry.Address)];

    /// <param name="keys">All keys of the person.</param>
    /// <param name="read">Says what a key can do now.</param>
    /// <returns>For each kind the sender has a key of. The one with fewer gaps comes first, then S/MIME, which more programs read without an addition.</returns>
    public static IReadOnlyList<KeyChoice> Find(IReadOnlyList<StoredKeyDto> keys, Func<StoredKeyDto, KeyDescription?> read, string from, IReadOnlyList<string> recipients)
    {
        var usable = keys.Select(key => (Key: key, Now: read(key))).Where(entry => entry.Now is not null).ToArray();
        return
        [
            .. new[] { KeyKinds.SecureMime, KeyKinds.OpenPgp }.Select(kind => new KeyChoice(kind, Pick(kind, from, key => key.CanSign, isOwn: true), Pick(kind, from, key => key.CanEncrypt, isOwn: true),
                    [.. recipients.Distinct(StringComparer.OrdinalIgnoreCase).Select(address => (address, Pick(kind, address, key => key.CanEncrypt, isOwn: false)))]))
                .Where(choice => choice.Signer is not null || choice.Reader is not null).OrderBy(choice => choice.Reader is null).ThenBy(choice => choice.Missing.Count)
        ];

        StoredKeyDto? Pick(string kind, string address, Func<KeyDescription, bool> can, bool isOwn) => usable
            .Where(entry => entry.Key.Kind == kind && entry.Key.Addresses.Contains(address.ToLowerInvariant()) && can(entry.Now!) && (!isOwn || entry.Key.ProtectedSecret is not null))
            .OrderByDescending(entry => entry.Key.ProtectedSecret is not null).ThenByDescending(entry => entry.Key.IsConfirmed).ThenByDescending(entry => entry.Key.CreatedAt)
            .Select(entry => entry.Key).FirstOrDefault();
    }
}
