namespace Cowlook.Contracts;

/// <summary>What somebody can write in the From field.</summary>
/// <param name="Domains">Domains to complete a typed name with, the own one first.</param>
/// <param name="CanType">Whether an address can be typed at all.</param>
/// <param name="Grants">What the mail server lists.</param>
public sealed record SenderOptions(IReadOnlyList<Identity> Identities, IReadOnlyList<Signature> Signatures, IReadOnlyList<string> Domains, bool CanType,
    IReadOnlyList<SenderGrant> Grants);
