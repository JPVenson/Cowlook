using Cowlook.Core.Rules;
using Cowlook.Providers.Sieve.Protocol;
using Cowlook.Providers.Sieve.Script;

namespace Cowlook.Providers.Sieve;

/// <summary>Derives from the announced extensions what can be offered. Nothing depends on the kind of server.</summary>
internal static class SieveCapabilityMap
{
    private static readonly (string Kind, string[] Extensions)[] Conditions =
    [
        (RuleConditionKinds.From, []),
        (RuleConditionKinds.To, []),
        (RuleConditionKinds.Subject, []),
        (RuleConditionKinds.SenderAddress, []),
        (RuleConditionKinds.RecipientAddress, []),
        (RuleConditionKinds.Size, []),
        (RuleConditionKinds.AllMessages, []),
        (RuleConditionKinds.Header, []),
        (RuleConditionKinds.Body, [SieveExtensions.Body]),
        (RuleConditionKinds.SubjectOrBody, [SieveExtensions.Body]),
        (RuleConditionKinds.HasAttachment, [SieveExtensions.Mime]),
        (RuleConditionKinds.RecipientIsMe, [SieveExtensions.Variables, SieveExtensions.Relational, SieveExtensions.Numeric])
    ];

    private static readonly (string Kind, string[] Extensions)[] Actions =
    [
        (RuleActionKinds.MarkAsRead, [SieveExtensions.Flags]),
        (RuleActionKinds.Flag, [SieveExtensions.Flags]),
        (RuleActionKinds.Categorize, [SieveExtensions.Flags]),
        (RuleActionKinds.CopyToFolder, [SieveExtensions.FileInto, SieveExtensions.Copy]),
        (RuleActionKinds.MoveToFolder, [SieveExtensions.FileInto]),
        (RuleActionKinds.Delete, [SieveExtensions.FileInto]),
        (RuleActionKinds.MarkAsJunk, [SieveExtensions.FileInto]),
        (RuleActionKinds.RedirectTo, [SieveExtensions.Copy])
    ];

    public static RuleCapabilities Rules(ManageSieveCapabilities server)
    {
        var actions = Supported(Actions, server);
        if (server.MaxRedirects == 0)
        {
            actions.Remove(RuleActionKinds.RedirectTo);
        }

        return new RuleCapabilities
        {
            IsSupported = true,
            Conditions = Supported(Conditions, server),
            Actions = actions,
            AttachmentsAreGuessed = true,
            PreviousScript = server.Extensions.Contains(SieveExtensions.Include),
            MaxRedirects = server.MaxRedirects
        };
    }

    public static MailboxSettingsCapabilities MailboxSettings(ManageSieveCapabilities server)
    {
        var canReply = server.Extensions.Contains(SieveExtensions.Vacation);
        var canForward = server.Extensions.Contains(SieveExtensions.Copy) && server.MaxRedirects != 0;
        return new MailboxSettingsCapabilities
        {
            AutomaticReply = canReply,
            ReplySchedule = canReply && server.Extensions.Contains(SieveExtensions.Date) && server.Extensions.Contains(SieveExtensions.Relational),
            ExternalReply = canReply && server.Extensions.Contains(SieveExtensions.Envelope),
            Forwarding = canForward,
            MaxForwardingAddresses = canForward ? Math.Min(FilterLimits.MaxForwardingAddresses, server.MaxRedirects ?? int.MaxValue) : 0
        };
    }

    private static HashSet<string> Supported((string Kind, string[] Extensions)[] table, ManageSieveCapabilities server) =>
        table.Where(entry => entry.Extensions.All(server.Extensions.Contains)).Select(entry => entry.Kind).ToHashSet(StringComparer.Ordinal);
}
