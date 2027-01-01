using Cowlook.Client.Core.Services;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Core.Rules;
using Xunit;
using Contract = Cowlook.Contracts;

namespace Cowlook.Tests;

public sealed class RuleMatcherTests
{
    private static readonly OwnAddresses Own = new(["me@example.test", "office@example.test"], ["catch.test"], "+");

    private static readonly MessageFactsDto Letter = new(MessageId.New(), 7, "Ann.Berg@Example.org", ["me+news@example.test", "ben@example.org"], ["cat@example.org"], "Harbour project", 5000, HasAttachments: true);

    public static TheoryData<RuleCondition, bool> Conditions => new()
    {
        { new AllMessagesCondition(), true },
        { new FromCondition(["ann.berg@example.org"]), true },
        { new FromCondition(["berg@example.org"]), false },
        { new SenderAddressCondition(["BERG@"]), true },
        { new ToCondition(["cat@example.org"]), true },
        { new ToCondition(["me@example.test"]), false }, // The filter compares the whole address, and this one has a tag.
        { new RecipientAddressCondition(["@example.org"]), true },
        { new SubjectCondition(["nothing", "HARBOUR"]), true },
        { new SubjectCondition(["nothing"]), false },
        { new HasAttachmentCondition(), true },
        { new SizeCondition(MinBytes: 5000), true },
        { new SizeCondition(MinBytes: 5001), false },
        { new SizeCondition(MaxBytes: 5000), true },
        { new SizeCondition(4000, 4999), false },
        { new RecipientIsMeCondition(RecipientScope.To), true },
        { new RecipientIsMeCondition(RecipientScope.Cc), false },
        { new RecipientIsMeCondition(RecipientScope.ToOrCc), true },
        { new RecipientIsMeCondition(RecipientScope.NotTo), false },
        { new RecipientIsMeCondition(RecipientScope.Only), false },
        { new BodyCondition(["seven"]), true },
        { new BodyCondition(["eight"]), false },
        { new SubjectOrBodyCondition(["project"]), true },
        { new SubjectOrBodyCondition(["eight"]), false },
        { new HeaderCondition("List-Id", ["seven"]), false },
        { new HeaderCondition("List-Id", ["eight", "news"]), true }
    };

    [Theory, MemberData(nameof(Conditions))]
    public void A_condition_decides_as_the_filter_of_the_mail_server(RuleCondition condition, bool expected)
    {
        Assert.Equal(expected, Matches(Rule(RuleMatch.All, [condition])));
        Assert.Equal(!expected, Matches(Rule(RuleMatch.All, [new AllMessagesCondition()], condition)));
    }

    [Fact]
    public void Conditions_are_combined_and_exceptions_are_alternatives()
    {
        var (yes, no) = (new SubjectCondition(["harbour"]), new SubjectCondition(["nothing"]));
        Assert.False(Matches(Rule(RuleMatch.All, [yes, no])));
        Assert.True(Matches(Rule(RuleMatch.Any, [yes, no])));
        Assert.False(Matches(Rule(RuleMatch.Any, [yes, no], no, yes)));
        Assert.True(new RuleMatcher(Rule(RuleMatch.All, [new RecipientIsMeCondition(RecipientScope.Only)]), Own, new Dictionary<RuleSearch, IReadOnlySet<long>>())
            .Matches(Letter with { To = ["anything@CATCH.test"], Cc = [] }));
    }

    [Fact]
    public void Only_what_is_not_stored_is_searched_for_and_only_once()
    {
        var rule = Rule(RuleMatch.All, [new BodyCondition(["a", "b"]), new SubjectOrBodyCondition(["a"]), new SubjectCondition(["c"])], new HeaderCondition("List-Id", ["a"]));
        Assert.Equal([new(null, "a"), new(null, "b"), new("List-Id", "a")], RuleMatcher.SearchesOf(rule));
    }

    [Fact]
    public void Actions_come_in_an_order_in_which_nothing_is_lost()
    {
        var (inbox, junk, trash, target) = (Folder("inbox"), Folder("junk"), Folder("trash"), Folder(null));
        Contract.FolderSummary[] folders = [inbox, junk, trash, target];
        Assert.Equal([new("copy", FolderId: target.Id), new("setRead", true), new("setFlagged", true), new("categorize", true, Category: "$label1"), new("categorize", true, Category: "travel"), new("move", FolderId: target.Id)],
            Actions(inbox, new("moveToFolder", target.Id), new("categorize", Category: "$label1"), new("flag"), new("categorize", Category: "travel"), new("markAsRead"), new("redirectTo", Recipients: ["x@example.org"]), new("copyToFolder", target.Id)));

        // To delete means the trash, also where cowlook would otherwise delete for good.
        Assert.Equal([new("move", FolderId: trash.Id)], Actions(junk, new Contract.RuleAction("delete")));
        Assert.Empty(Actions(junk, new Contract.RuleAction("markAsJunk")));
        Assert.Empty(Actions(target, new("moveToFolder", target.Id), new("copyToFolder", target.Id)));

        IReadOnlyList<Contract.MessageAction> Actions(Contract.FolderSummary source, params Contract.RuleAction[] actions) =>
            RuleRunService.ActionsOf(new("Rule", true, "all", [], [], actions, StopProcessing: true), source, folders);
    }

    private static bool Matches(MailRule rule) => new RuleMatcher(rule, Own, RuleMatcher.SearchesOf(rule).ToDictionary(search => search,
        search => (IReadOnlySet<long>)(search is { Header: null, Text: "seven" } or { Header: "List-Id", Text: "news" } ? new HashSet<long> { 7 } : []))).Matches(Letter);

    private static MailRule Rule(RuleMatch match, IReadOnlyList<RuleCondition> conditions, params RuleCondition[] exceptions) => new()
    {
        Id = RuleId.New(), Name = "Rule", Enabled = true, Match = match, Conditions = conditions, Exceptions = exceptions, Actions = [new MarkAsReadAction()], StopProcessing = false
    };

    private static readonly Guid Account = Guid.NewGuid();

    private static Contract.FolderSummary Folder(string? role) => new(Guid.CreateVersion7(), Account, role ?? "Projects", null, role, 0, 0);
}
