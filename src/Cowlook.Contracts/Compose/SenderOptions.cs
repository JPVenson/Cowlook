namespace Cowlook.Contracts;

/// <summary>What somebody can write in the From field, and how large a message can be.</summary>
/// <param name="Domains">Domains to complete a typed name with, the own one first.</param>
/// <param name="CanType">Whether an address can be typed at all.</param>
/// <param name="Grants">What the mail server lists.</param>
/// <param name="MaxMessageBytes">The largest message the mail server takes, with its files as they travel, or null if it names no limit.</param>
public sealed record SenderOptions(IReadOnlyList<Identity> Identities, IReadOnlyList<Signature> Signatures, IReadOnlyList<string> Domains, bool CanType,
    IReadOnlyList<SenderGrant> Grants, long? MaxMessageBytes = null);
