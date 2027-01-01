using Cowlook.Core.Rules;
using Cowlook.Providers.Sieve.Script;

namespace Cowlook.Providers.Sieve;

/// <summary>Combines the documents of a user with what the script needs to know about the account.</summary>
internal static class ScriptModels
{
    private static readonly DateTimeOffset FirstReply = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static ScriptModel Create(
        RuleSet rules, AutomaticReply reply, MailForwarding forwarding, ScriptPrevious? previous, ScriptModel? before, FilterContext context,
        DateTimeOffset now)
    {
        var own = Own(context);
        return new ScriptModel
        {
            Guard = context.Guard,
            Own = own,
            Folders = new ScriptFolders(
                context.PathOf(context.TrashFolder) ?? before?.Folders.Trash, context.PathOf(context.JunkFolder) ?? before?.Folders.Junk),
            Reply = new ScriptReply(reply, NextNumber(before?.Reply, reply, now), Sender(context, own)),
            Forwarding = forwarding,
            Rules = rules.Rules,
            Previous = previous is null ? null : previous with { Enabled = rules.IncludePrevious }
        };
    }

    public static RuleSet RulesOf(ScriptModel? model) =>
        model is null ? RuleSet.Empty : new RuleSet(model.Rules, model.Previous?.Enabled ?? false);

    public static IReadOnlyList<RedirectTarget> TargetsOf(ScriptModel? model) => model is null
        ? []
        :
        [
            .. model.Forwarding.Enabled ? model.Forwarding.Addresses.Select(address => new RedirectTarget(address, RedirectSource.Forwarding)) : [],
            .. model.Rules.Where(rule => rule.Enabled).SelectMany(rule => rule.Actions.OfType<RedirectToAction>()
                .SelectMany(action => action.Recipients).Select(address => new RedirectTarget(address, RedirectSource.Rule, rule.Id)))
        ];

    /// <summary>The version a new model gives its documents. It depends on nothing but their content.</summary>
    public static DocumentVersions VersionsOf(RuleSet rules, AutomaticReply reply, MailForwarding forwarding)
    {
        var json = ScriptJson.Context;
        return new DocumentVersions(
            Version(SieveGenerator.ToJson(rules, json.RuleSet)),
            Version(SieveGenerator.ToJson(reply, json.AutomaticReply)),
            Version(SieveGenerator.ToJson(forwarding, json.MailForwarding)));
    }

    private static string Version(string json) => ScriptReader.RevisionOf(System.Text.Encoding.ASCII.GetBytes(json));

    // Sorted, so that the order in which aliases are listed does not make the script look outdated.
    private static OwnAddresses Own(FilterContext context) => new(
        [
            .. context.OwnAddresses.Addresses.Append(context.MailboxAddress)
                .Select(address => MailAddressSyntax.TryNormalize(address, out var normalized) ? normalized : null)
                .OfType<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase)
        ],
        [
            .. context.OwnAddresses.Domains
                .Select(domain => MailAddressSyntax.TryNormalizeDomain(domain, out var normalized) ? normalized : null)
                .OfType<string>()
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
        ],
        context.OwnAddresses.Delimiter);

    private static ReplySender Sender(FilterContext context, OwnAddresses own)
    {
        var isOwn = MailAddressSyntax.TryNormalize(context.Sender.Address, out var address)
            && (own.Contains(address) || own.Domains.Contains(MailAddressSyntax.DomainOf(address), StringComparer.Ordinal));
        if (!isOwn && !MailAddressSyntax.TryNormalize(context.MailboxAddress, out address))
        {
            throw new FilterException(FilterError.Unsupported, "Filters are not possible for a mailbox with this address.");
        }

        var name = context.Sender.Name is { } text ? new string([.. text.Where(character => !char.IsControl(character))]).Trim() : null;
        return new ReplySender(address, string.IsNullOrEmpty(name) || !FilterText.IsSingleLine(name) ? null : name);
    }

    // The mail server remembers for up to 30 days who got the reply of which number. Counting seconds instead of replies keeps
    // a number from coming back after the script was lost and started anew.
    private static int NextNumber(ScriptReply? before, AutomaticReply reply, DateTimeOffset now)
    {
        var number = before?.Number ?? 0;
        var isNews = reply.Mode != AutomaticReplyMode.Disabled
            && (before is null || before.Reply.Mode == AutomaticReplyMode.Disabled
                || before.Reply.Text != reply.Text || before.Reply.ExternalText != reply.ExternalText || before.Reply.Subject != reply.Subject
                || before.Reply.Html != reply.Html || before.Reply.ExternalHtml != reply.ExternalHtml);
        return isNews ? Math.Max(number + 1, (int)Math.Clamp((now - FirstReply).TotalSeconds, 1, int.MaxValue)) : number;
    }
}
