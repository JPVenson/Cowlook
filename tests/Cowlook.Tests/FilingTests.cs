using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>Ignored conversations and senders whose mail always goes to the same folder, without a server.</summary>
public sealed class FilingTests : IDisposable
{
    private const string Rule = "Ignored";
    private readonly ClientServiceTests.FakeMailRepository _mailbox = new();
    private readonly FilterServiceTests.FakeFilterRepository _rules = new();
    private readonly ClientSession _session = new(new FakeTab());
    private readonly MailService _mail;
    private readonly FilterService _filters;
    private readonly FilingService _filing;
    private readonly Dictionary<string, FolderSummary> _folders = new[] { "inbox", "sent", "trash", "projects" }
        .ToDictionary(role => role, role => new FolderSummary(Guid.CreateVersion7(), Guid.Empty, role, null, role == "projects" ? null : role, 0, 0));
    private readonly List<MessageDetail> _messages = [];

    public FilingTests()
    {
        _mail = new(_mailbox, _session, TimeProvider.System);
        _filters = new(_rules, _mail, _session);
        _filing = new(_mailbox, _mail, _filters, _session);
        _session.Begin(Guid.CreateVersion7());
        _mailbox.Detail = id => _messages.Single(message => message.Summary.Id == id);
        _mailbox.Thread = id => new(id, [.. _messages.Select(message => message.Summary)]);
        _rules.Set("a", "b");
    }

    private IReadOnlyList<RuleEntry> Rules => _rules.Rules.Items;

    public void Dispose()
    {
        _filters.Dispose();
        _session.Dispose();
    }

    [Fact]
    public async Task An_ignored_conversation_leaves_with_everything_that_follows()
    {
        await _mail.OpenAsync([.. _folders.Values]);
        Add("inbox", "<first@x>");
        Add("sent", "<own@x>", "<first@x>");
        var last = Add("projects", "<last@x>", "<first@x>", "<own@x>", "<third@x>", "<fourth@x>");
        Assert.False(_filing.IsIgnored(last));
        Assert.True(await _filing.IgnoreAsync(last.Summary, Rule));

        // It comes first, so that no other rule files the answer before.
        Assert.Equal([Rule, "a", "b"], Rules.Select(rule => rule.Name));
        Assert.Equal(("any", true, "delete"), (Rules[0].Match, Rules[0].StopProcessing, Assert.Single(Rules[0].Actions).Type));
        Assert.Equal(["References", "In-Reply-To"], Rules[0].Conditions.Select(condition => condition.Name));
        Assert.All(Rules[0].Conditions, condition => Assert.Equal(["first@x", "third@x", "fourth@x", "last@x"], condition.Values!));

        // What the person has written stays.
        Assert.Equal([_folders["inbox"].Id, _folders["projects"].Id], _mailbox.Batches.Select(batch => batch.Target.SourceFolderId!.Value));
        Assert.All(_mailbox.Batches, batch => Assert.Equal("delete", batch.Action.Type));
        Assert.All(_messages, message => Assert.True(_filing.IsIgnored(message)));
    }

    [Fact]
    public async Task Another_conversation_joins_the_same_rule_and_can_leave_it_again()
    {
        await _mail.OpenAsync([.. _folders.Values]);
        await _filing.IgnoreAsync(Add("trash", "<first@x>").Summary, Rule);
        _messages.Clear();
        await _filing.IgnoreAsync(Add("trash", "<other@x>").Summary, "Another name");
        Assert.Equal([Rule, "a", "b"], Rules.Select(rule => rule.Name));
        Assert.Equal(["first@x", "other@x"], FilingRules.IdsOf(Rules[0]));
        Assert.Empty(_mailbox.Batches);

        // It was ignored at the last message, and somebody takes it back at the first one.
        await _filing.IgnoreAsync(Add("trash", "<answer@x>", "<other@x>").Summary, Rule);
        Assert.True(await _filing.StopIgnoringAsync(_messages[0].Summary));
        Assert.Equal(["first@x"], FilingRules.IdsOf(Rules[0]));
        var batch = Assert.Single(_mailbox.Batches);
        Assert.Equal(("move", _folders["inbox"].Id, 2), (batch.Action.Type, batch.Action.FolderId!.Value, batch.Target.MessageIds!.Count));

        _messages.Clear();
        await _filing.StopIgnoringAsync(Add("inbox", "<first@x>").Summary);
        Assert.Equal(["a", "b"], Rules.Select(rule => rule.Name));
    }

    [Fact]
    public async Task Nothing_moves_if_the_rule_cannot_be_saved()
    {
        await _mail.OpenAsync([.. _folders.Values]);
        _rules.Refusal = FilterServiceTests.Refusal(ProblemCodes.LimitExceeded);
        var message = Add("inbox", "<first@x>");
        Assert.False(await _filing.IgnoreAsync(message.Summary, Rule));
        Assert.False(await _filing.AlwaysMoveAsync(message.Summary, _folders["projects"].Id, "To projects"));

        // A message without an id cannot be recognised in an answer.
        _rules.Refusal = null;
        Assert.False(await _filing.IgnoreAsync(Add("inbox", null).Summary, Rule));
        Assert.Empty(_mailbox.Batches);
    }

    [Fact]
    public void Old_conversations_are_given_up_before_the_rule_gets_too_long()
    {
        string[] ids = [.. Enumerable.Range(0, FilingRules.MostIds + 20).Select(number => $"{number}@x")];
        var rule = FilingRules.WithIds(FilingRules.CreateIgnoring(Rule), ids)!;
        Assert.True(FilingRules.Ignores(rule));
        Assert.Equal((10, 100, FilingRules.MostIds, "20@x"), (rule.Conditions.Count, rule.Conditions.Max(condition => condition.Values!.Count), FilingRules.IdsOf(rule).Count, FilingRules.IdsOf(rule)[0]));
        Assert.Equal(["a@x"], FilingRules.Clean([" <a@x> ", "", "<>", "with space@x", new string('x', 1000)]));

        // What somebody has changed by hand is a rule of their own.
        Assert.False(FilingRules.Ignores(rule with { Actions = [new("delete"), new("markAsRead")] }));
        Assert.False(FilingRules.Ignores(rule with { Enabled = false }));
        Assert.False(FilingRules.Ignores(rule with { Conditions = [.. rule.Conditions, new("header", Values: ["x"], Name: "Subject")] }));
    }

    [Fact]
    public void Every_sender_goes_to_one_folder()
    {
        var (projects, news) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var ignoring = FilingRules.WithIds(FilingRules.CreateIgnoring(Rule), ["a@x"])!;
        IReadOnlyList<RuleEntry> rules = [ignoring, new("own", true, "all", [new("subject", Values: ["x"])], [], [new("moveToFolder", news)], true)];
        rules = FilingRules.MoveSender(rules, "dana@example.org", projects, "To projects");
        rules = FilingRules.MoveSender(rules, "ben@example.org", projects, "To projects");
        rules = FilingRules.MoveSender(rules, "BEN@example.org", projects, "To projects");
        Assert.Equal([Rule, "To projects", "own"], rules.Select(rule => rule.Name));
        Assert.Equal(["dana@example.org", "ben@example.org"], rules[1].Conditions[0].Addresses!);

        rules = FilingRules.MoveSender(rules, "ben@example.org", news, "To news");
        Assert.Equal([Rule, "To news", "To projects", "own"], rules.Select(rule => rule.Name));
        Assert.Equal(["dana@example.org"], rules[2].Conditions[0].Addresses!);
        rules = FilingRules.MoveSender(rules, "dana@example.org", news, "To news");
        Assert.Equal([Rule, "To news", "own"], rules.Select(rule => rule.Name));
        Assert.Equal(["ben@example.org", "dana@example.org"], rules[1].Conditions[0].Addresses!);
    }

    [Fact]
    public async Task Always_moving_takes_along_what_is_already_there()
    {
        await _mail.OpenAsync([.. _folders.Values]);
        var message = Add("inbox", "<first@x>");
        _mailbox.Query = query => Task.FromResult(new MessageWindow("state", 1, 0, false, [new(message.Summary.Id, message.Summary)], null, IsComplete: true));
        Assert.True(await _filing.AlwaysMoveAsync(message.Summary, _folders["projects"].Id, "To projects"));
        Assert.Equal(["To projects", "a", "b"], Rules.Select(rule => rule.Name));
        var batch = Assert.Single(_mailbox.Batches);
        Assert.Equal(("move", _folders["projects"].Id, _folders["inbox"].Id), (batch.Action.Type, batch.Action.FolderId!.Value, batch.Target.SourceFolderId!.Value));
    }

    private MessageDetail Add(string folder, string? id, params string[] references)
    {
        var message = new MessageDetail(new(Guid.CreateVersion7(), Guid.Empty, _folders[folder].Id, Guid.Empty, "mail", "Hello", new("Dana", "dana@example.org"), [], 0,
            DateTimeOffset.UnixEpoch, null, 1, "", false, false, false, false, false, false, "normal", false, false, []), [], [], [], [], null, id, references);
        _messages.Add(message);
        return message;
    }
}
