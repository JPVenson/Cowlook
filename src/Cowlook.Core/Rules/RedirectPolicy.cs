namespace Cowlook.Core.Rules;

/// <summary>Where the operator lets mail be redirected to.</summary>
/// <param name="AllowedDomains">
/// Null allows every target. Otherwise only these domains, without their sub-domains, and the domains of the account itself.
/// </param>
public sealed record RedirectPolicy(IReadOnlyList<string>? AllowedDomains)
{
    public static RedirectPolicy Unrestricted { get; } = new(AllowedDomains: null);

    public bool Allows(string address, OwnAddresses own)
    {
        if (AllowedDomains is null)
        {
            return true;
        }

        var domain = MailAddressSyntax.DomainOf(address);
        return AllowedDomains.Contains(domain, StringComparer.OrdinalIgnoreCase)
            || own.InternalDomains().Contains(domain, StringComparer.OrdinalIgnoreCase);
    }
}
