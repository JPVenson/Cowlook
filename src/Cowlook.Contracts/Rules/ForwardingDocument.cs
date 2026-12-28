namespace Cowlook.Contracts;

/// <param name="State">A constant of <see cref="RuleStates"/>. It can be changed in <c>empty</c> and <c>managed</c> only.</param>
/// <param name="KeepCopy">Without a copy, forwarded mail reaches neither the rules nor the previous filters.</param>
/// <param name="AllowedDomains">Domains mail may be sent on to besides those of the account, or null for every domain.</param>
public sealed record ForwardingDocument(
    Guid AccountId,
    string Etag,
    string State,
    bool Enabled,
    IReadOnlyList<string> Addresses,
    bool KeepCopy,
    bool IsSupported,
    int MaxAddresses,
    IReadOnlyList<string>? AllowedDomains);
