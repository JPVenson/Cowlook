namespace Cowlook.Core.Rules;

/// <summary>Every address that delivers to the mailbox, in the form of <see cref="MailAddressSyntax"/>.</summary>
/// <param name="Domains">Domains whose catch-all delivers to the mailbox.</param>
/// <param name="Delimiter">What separates a tag from the local part, <c>+</c> on mailcow, or null.</param>
public sealed record OwnAddresses(IReadOnlyList<string> Addresses, IReadOnlyList<string> Domains, string? Delimiter = null)
{
    /// <summary>Exact addresses, with or without a tag. An address of a catch-all domain may belong to somebody else.</summary>
    public bool Contains(string address) => Addresses.Any(own => MailAddressSyntax.AreSame(own, WithoutTag(address)) || MailAddressSyntax.AreSame(own, address));

    /// <summary>The domains whose senders count as internal.</summary>
    public IReadOnlyList<string> InternalDomains() =>
        [.. Addresses.Select(MailAddressSyntax.DomainOf).Concat(Domains).Select(domain => domain.ToLowerInvariant()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    private string WithoutTag(string address)
    {
        var at = address.LastIndexOf('@');
        var tag = string.IsNullOrEmpty(Delimiter) ? -1 : address.IndexOf(Delimiter, StringComparison.Ordinal);
        return tag > 0 && tag < at ? address[..tag] + address[at..] : address;
    }
}
