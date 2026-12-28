using Cowlook.Core.Identifiers;
using Cowlook.Core.Rules;

namespace Cowlook.Providers.Sieve.Integration.Tests;

/// <summary>The folders both servers create for everybody, and shortcuts for rules.</summary>
internal static class Accounts
{
    public const string UmlautPath = "Größe & Maß/ÄÖÜ 日本";

    public static readonly FolderId Archive = FolderId.New();
    public static readonly FolderId Trash = FolderId.New();
    public static readonly FolderId Junk = FolderId.New();
    public static readonly FolderId Umlauts = FolderId.New();
    public static readonly FolderId Missing = FolderId.New();

    public static FilterContext ContextOf(MailServer server) => new()
    {
        Folders = new Dictionary<FolderId, string>
        {
            [Archive] = "Archive",
            [Trash] = "Trash",
            [Junk] = "Junk",
            [Umlauts] = UmlautPath,
            [Missing] = "cowlook test/not there"
        },
        TrashFolder = Trash,
        JunkFolder = Junk,
        OwnAddresses = new OwnAddresses([server.User], [], "+"),
        MailboxAddress = server.User,
        Sender = new ReplySender(server.User, "Müller, Jörg")
    };

    public static MailRule Rule(string name, RuleCondition condition, params IReadOnlyList<RuleAction> actions) => new()
    {
        Id = default,
        Name = name,
        Enabled = true,
        Match = RuleMatch.All,
        Conditions = [condition],
        Exceptions = [],
        Actions = actions,
        StopProcessing = true
    };
}
