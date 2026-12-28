using System.Collections.Concurrent;
using Cowlook.Core.Broker;
using Cowlook.Providers.Mailcow.Api;

namespace Cowlook.Providers.Mailcow.Broker;

/// <summary>
/// Lists what a mailbox may send as (architecture/07, section 4.2). mailcow's answers name other people's mailboxes too;
/// nothing of that leaves this class.
/// </summary>
internal sealed class SenderDirectory(IMailcowApi api, TimeProvider clock)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);
    private readonly ConcurrentDictionary<string, (DateTimeOffset At, IReadOnlyList<MailcowAlias> Aliases)> _aliases = new(StringComparer.Ordinal);

    public async Task<MailboxDetails?> FindAsync(string address, CancellationToken cancellationToken)
    {
        if (await api.FindMailboxAsync(address, cancellationToken) is not { } mailbox)
        {
            return null;
        }

        var aliasDomains = await api.ListAliasDomainsAsync(cancellationToken);
        IEnumerable<string> TwinsOf(string domain) =>
            aliasDomains.Where(entry => entry.Value.Equals(domain, StringComparison.OrdinalIgnoreCase)).Select(entry => entry.Key);

        var own = new[] { mailbox.Domain }.Concat(TwinsOf(mailbox.Domain)).ToArray();
        var senders = new Dictionary<string, ListedSender>(StringComparer.OrdinalIgnoreCase);
        void Add(string pattern, string source) => senders.TryAdd(pattern, new(pattern, source));

        Add(address, "ownAddress");
        var localPart = address[..address.LastIndexOf('@')];
        foreach (var domain in own.Skip(1))
        {
            Add($"{localPart}@{domain}", "aliasDomain");
        }

        var permitted = mailbox.SenderPermissions.Where(permission => permission.Contains('@', StringComparison.Ordinal))
            .Select(permission => permission[(permission.LastIndexOf('@') + 1)..]);
        foreach (var domain in own.Concat(permitted).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var alias in (await ListAsync(domain, cancellationToken)).Where(alias => alias.MaySend && alias.Targets.Contains(address)))
            {
                var isCatchAll = alias.Address.StartsWith('@');
                Add(isCatchAll ? "*" + alias.Address : alias.Address,
                    isCatchAll ? "catchAll" : alias.Targets.Count == 1 ? "alias" : "sharedAlias");
            }
        }

        foreach (var permission in mailbox.SenderPermissions)
        {
            if (permission == "*")
            {
                Add("*", "acl");
            }
            else if (permission.LastIndexOf('@') is >= 0 and var at)
            {
                var pattern = at == 0 ? "*" : permission[..at];
                foreach (var domain in TwinsOf(permission[(at + 1)..]).Prepend(permission[(at + 1)..]))
                {
                    Add($"{pattern}@{domain}", "acl");
                }
            }
        }

        return new(mailbox.DisplayName, own, [.. senders.Values]);
    }

    /// <summary>Many mailboxes share a domain, so one answer serves all of them for a while.</summary>
    private async Task<IReadOnlyList<MailcowAlias>> ListAsync(string domain, CancellationToken cancellationToken)
    {
        if (_aliases.TryGetValue(domain, out var cached) && clock.GetUtcNow() - cached.At < Lifetime)
        {
            return cached.Aliases;
        }

        var aliases = await api.ListAliasesAsync(domain, cancellationToken);
        _aliases[domain] = (clock.GetUtcNow(), aliases);
        return aliases;
    }
}
