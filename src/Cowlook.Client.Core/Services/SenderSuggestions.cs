using System.Text.RegularExpressions;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Completes what somebody types into the From field (specs/ui-03, section 5.4). The first entry is what Enter takes.</summary>
public static partial class SenderSuggestions
{
    private const int MaxItems = 8;

    public static IReadOnlyList<MailAddress> Create(string text, SenderOptions options)
    {
        text = text.Trim();
        var identities = options.Identities.Select(identity => new MailAddress(identity.DisplayName, identity.Address)).ToArray();
        if (text.Length == 0)
        {
            return [.. identities.Take(MaxItems)];
        }

        var found = new List<MailAddress>();
        if (options.CanType && Local().Match(text) is { Success: true } match)
        {
            var (local, domain) = (match.Groups["local"].Value, match.Groups["domain"].Value);
            if (match.Groups["at"].Length == 0)
            {
                found.AddRange(identities.Where(identity => identity.Address.StartsWith($"{local}@", StringComparison.OrdinalIgnoreCase)));
                found.AddRange(options.Domains.Select(other => Named($"{local}@{other}")));
            }
            else
            {
                if (RecipientParser.IsAddress(text))
                {
                    found.Add(Named(text));
                }

                found.AddRange(options.Domains.Where(other => other.StartsWith(domain, StringComparison.OrdinalIgnoreCase)).Select(other => Named($"{local}@{other}")));
            }
        }

        found.AddRange(identities.Where(identity => identity.Address.Contains(text, StringComparison.OrdinalIgnoreCase)
            || identity.Name?.Contains(text, StringComparison.CurrentCultureIgnoreCase) == true));
        return [.. found.DistinctBy(address => address.Address, StringComparer.OrdinalIgnoreCase).Take(MaxItems)];

        // The name last used with the address, otherwise the usual one.
        MailAddress Named(string address) => identities.FirstOrDefault(identity => identity.Address.Equals(address, StringComparison.OrdinalIgnoreCase))
            ?? new(options.Identities.FirstOrDefault(identity => identity.IsDefault)?.DisplayName, address);
    }

    [GeneratedRegex(@"^(?<local>[A-Za-z0-9.!#$%&'*+/=?^_`{|}~-]+)(?<at>@(?<domain>\S*))?$")]
    private static partial Regex Local();
}
