using Cowlook.Core.Identifiers;
using Cowlook.Core.Rules;
using Cowlook.Providers.Sieve.Script;

namespace Cowlook.Providers.Sieve.Tests;

/// <summary>One account with a few folders, and shortcuts for rules.</summary>
internal static class Sample
{
    public static readonly FolderId Newsletters = Folder(1);
    public static readonly FolderId Umlauts = Folder(2);
    public static readonly FolderId Trash = Folder(3);
    public static readonly FolderId Junk = Folder(4);

    public static FilterContext Context { get; } = new()
    {
        Folders = new Dictionary<FolderId, string>
        {
            [Newsletters] = "Newsletters",
            [Umlauts] = "Entwürfe/Größe & Maß 日本",
            [Trash] = "Trash",
            [Junk] = "Junk"
        },
        TrashFolder = Trash,
        JunkFolder = Junk,
        OwnAddresses = new OwnAddresses(["anna@example.org", "a.schmidt@example.org"], [], "+"),
        MailboxAddress = "anna@example.org",
        Sender = new ReplySender("anna@example.org", "Anna Schmidt")
    };

    /// <summary>What Pigeonhole on mailcow offers (spike G5).</summary>
    public static IReadOnlySet<string> MailcowExtensions { get; } =
        ("fileinto reject envelope encoded-character vacation subaddress comparator-i;ascii-numeric relational regex imap4flags copy include "
        + "variables body enotify environment mailbox date index ihave duplicate mime foreverypart extracttext vacation-seconds editheader")
        .Split(' ').ToHashSet();

    public static RuleCapabilities Rules { get; } = SieveCapabilityMap.Rules(new() { Extensions = MailcowExtensions, MaxRedirects = 100 });

    public static MailboxSettingsCapabilities Settings { get; } =
        SieveCapabilityMap.MailboxSettings(new() { Extensions = MailcowExtensions, MaxRedirects = 100 });

    public static MailRule Rule(string name, RuleCondition condition, params IReadOnlyList<RuleAction> actions) => new()
    {
        Id = RuleId.New(),
        Name = name,
        Enabled = true,
        Match = RuleMatch.All,
        Conditions = [condition],
        Exceptions = [],
        Actions = actions,
        StopProcessing = true
    };

    public static ScriptModel Model(params IReadOnlyList<MailRule> rules) => new()
    {
        Guard = SpamGuard.Mailcow,
        Own = new OwnAddresses(["a.schmidt@example.org", "anna@example.org"], [], "+"),
        Folders = new ScriptFolders("Trash", "Junk"),
        Reply = new ScriptReply(AutomaticReply.Off, 0, new ReplySender("anna@example.org", "Anna Schmidt")),
        Forwarding = MailForwarding.Off,
        Rules = rules
    };

    public static string Text(this GeneratedScript script) => System.Text.Encoding.UTF8.GetString(script.Content);

    /// <summary>The code without the model block.</summary>
    public static string Code(this GeneratedScript script)
    {
        var text = script.Text();
        return text[text.IndexOf("\r\n", text.IndexOf("\n" + SieveGenerator.BlockEnd, StringComparison.Ordinal), StringComparison.Ordinal)..];
    }

    private static FolderId Folder(byte number) => new(new Guid(0x0193e2b0, 0, 0x7000, 0x80, 0, 0, 0, 0, 0, 0, number));
}
