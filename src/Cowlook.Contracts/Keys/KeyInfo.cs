namespace Cowlook.Contracts;

/// <summary>A key for signed or encrypted mail, without its secret half.</summary>
/// <param name="Kind"><c>smime</c> or <c>openpgp</c>.</param>
/// <param name="Issuer">The authority behind a certificate, or null.</param>
/// <param name="IsOwn">It belongs to this person. All others are for checking what other people have signed.</param>
/// <param name="IsUnlocked">The passphrase was entered in this session.</param>
/// <param name="IsConfirmed">The person has made sure that this key of somebody else is genuine.</param>
/// <param name="CanSign">Also false for a key that has ended.</param>
/// <param name="PublishableAddresses">Under these everybody could find the key. Empty if the server has no directory of keys, or the key belongs to none of the person's mailboxes there.</param>
public sealed record KeyInfo(
    Guid Id, string Kind, string Fingerprint, string Name, IReadOnlyList<string> Addresses, string Algorithm, string? Issuer, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt,
    bool IsOwn, bool IsUnlocked, bool IsConfirmed, bool CanSign, bool CanEncrypt, IReadOnlyList<string> PublishableAddresses, bool IsPublished = false);
