using Cowlook.Contracts;
using Cowlook.Core;
using Cowlook.Persistence;
using Xunit;

namespace Cowlook.Tests;

public sealed class DemoMessageActionTests
{
    [Fact]
    public void Actions_change_only_the_scoped_account_and_keep_the_coastal_search_fixture()
    {
        var mailbox = new DemoMailbox(TimeProvider.System);
        var database = new CowlookDbContext(TimeProvider.System, demoMailbox: mailbox);
        var first = new PrincipalScope(database.EnsureDevelopmentPrincipal("coastal-first"));
        var second = new PrincipalScope(database.EnsureDevelopmentPrincipal("coastal-second"));
        var firstInbox = database.GetFolders(first).Single(folder => folder.Role == "inbox");
        var secondInbox = database.GetFolders(second).Single(folder => folder.Role == "inbox");
        var beforeUnread = firstInbox.Unread;

        var coastal = mailbox.Query(firstInbox.AccountId, "inbox", new DemoQuery(firstInbox.Id, "coastal"));
        var message = Assert.Single(coastal.Items);
        Assert.Equal("Nora Fischer", message.Sender);
        Assert.True(message.IsUnread);

        Assert.Equal(1, mailbox.ApplyAction(firstInbox.AccountId, "inbox", [message.Id], "read"));
        database.RefreshDemoFolders(first);
        Assert.False(Assert.Single(mailbox.Query(firstInbox.AccountId, "inbox", new DemoQuery(firstInbox.Id, "coastal")).Items).IsUnread);
        Assert.True(Assert.Single(mailbox.Query(secondInbox.AccountId, "inbox", new DemoQuery(secondInbox.Id, "coastal")).Items).IsUnread);
        Assert.Equal(beforeUnread - 1, database.GetFolders(first).Single(folder => folder.Role == "inbox").Unread);
    }

    [Fact]
    public void Move_actions_update_folder_membership_and_counts()
    {
        var mailbox = new DemoMailbox(TimeProvider.System);
        var database = new CowlookDbContext(TimeProvider.System, demoMailbox: mailbox);
        var scope = new PrincipalScope(database.EnsureDevelopmentPrincipal("action-user"));
        var folders = database.GetFolders(scope);
        var inbox = folders.Single(folder => folder.Role == "inbox");
        var archive = folders.Single(folder => folder.Role == "archive");
        var message = Assert.Single(mailbox.Query(inbox.AccountId, inbox.Role, new DemoQuery(inbox.Id, "coastal")).Items).Id;
        var beforeInbox = mailbox.Counts(inbox.AccountId, "inbox");
        var beforeArchive = mailbox.Counts(inbox.AccountId, "archive");

        Assert.Equal(1, mailbox.ApplyAction(inbox.AccountId, inbox.Role, [message], "archive"));
        database.RefreshDemoFolders(scope);

        Assert.Empty(mailbox.Query(inbox.AccountId, inbox.Role, new DemoQuery(inbox.Id, "coastal")).Items);
        Assert.Single(mailbox.Query(inbox.AccountId, archive.Role, new DemoQuery(archive.Id, "coastal")).Items);
        Assert.Equal(beforeInbox.Total - 1, database.GetFolders(scope).Single(folder => folder.Role == "inbox").Total);
        Assert.Equal(beforeArchive.Total + 1, database.GetFolders(scope).Single(folder => folder.Role == "archive").Total);
    }

    [Theory]
    [InlineData("read")]
    [InlineData("unread")]
    [InlineData("flag")]
    [InlineData("unflag")]
    [InlineData("pin")]
    [InlineData("unpin")]
    [InlineData("archive")]
    [InlineData("trash")]
    [InlineData("junk")]
    [InlineData("inbox")]
    public void Contract_accepts_each_demo_action(string action)
    {
        var request = new DemoMessageAction(Guid.CreateVersion7(), [Guid.CreateVersion7()], action);
        Assert.True(request.IsValid());
    }

    [Fact]
    public void Contract_rejects_duplicate_or_oversized_bulk_actions()
    {
        var id = Guid.CreateVersion7();
        Assert.False(new DemoMessageAction(Guid.CreateVersion7(), [id, id], "pin").IsValid());
        Assert.False(new DemoMessageAction(Guid.CreateVersion7(), Enumerable.Repeat(Guid.CreateVersion7(), 101).ToArray(), "pin").IsValid());
        Assert.False(new DemoMessageAction(Guid.CreateVersion7(), [id], "unknown").IsValid());
    }

    [Fact]
    public void Undo_contract_rejects_empty_or_unbounded_tokens()
    {
        Assert.False(new DemoUndoAction(Guid.CreateVersion7(), "").IsValid());
        Assert.False(new DemoUndoAction(Guid.CreateVersion7(), new string('x', 129)).IsValid());
        Assert.True(new DemoUndoAction(Guid.CreateVersion7(), "token").IsValid());
    }

    [Fact]
    public void Pin_and_undo_restore_the_original_state_with_account_scope()
    {
        var mailbox = new DemoMailbox(TimeProvider.System);
        var database = new CowlookDbContext(TimeProvider.System, demoMailbox: mailbox);
        var first = new PrincipalScope(database.EnsureDevelopmentPrincipal("pin-user"));
        var inbox = database.GetFolders(first).Single(folder => folder.Role == "inbox");
        var message = Assert.Single(mailbox.Query(inbox.AccountId, inbox.Role,
            new DemoQuery(inbox.Id, "coastal")).Items);

        var applied = mailbox.ApplyActionWithUndo(inbox.AccountId, inbox.Role, [message.Id], "pin");
        Assert.Equal(1, applied.Changed);
        Assert.True(Assert.Single(mailbox.Query(inbox.AccountId, inbox.Role,
            new DemoQuery(inbox.Id, "coastal")).Items).IsPinned);

        Assert.Equal(1, mailbox.UndoAction(inbox.AccountId, applied.UndoToken!));
        Assert.False(Assert.Single(mailbox.Query(inbox.AccountId, inbox.Role,
            new DemoQuery(inbox.Id, "coastal")).Items).IsPinned);
    }

    [Fact]
    public void Undo_token_cannot_cross_account_boundaries()
    {
        var mailbox = new DemoMailbox(TimeProvider.System);
        var database = new CowlookDbContext(TimeProvider.System, demoMailbox: mailbox);
        var first = new PrincipalScope(database.EnsureDevelopmentPrincipal("undo-first"));
        var second = new PrincipalScope(database.EnsureDevelopmentPrincipal("undo-second"));
        var firstInbox = database.GetFolders(first).Single(folder => folder.Role == "inbox");
        var secondInbox = database.GetFolders(second).Single(folder => folder.Role == "inbox");
        var message = Assert.Single(mailbox.Query(firstInbox.AccountId, firstInbox.Role,
            new DemoQuery(firstInbox.Id, "coastal")).Items);
        var applied = mailbox.ApplyActionWithUndo(firstInbox.AccountId, firstInbox.Role, [message.Id], "archive");

        Assert.Equal(0, mailbox.UndoAction(secondInbox.AccountId, applied.UndoToken!));
        Assert.Empty(mailbox.Query(firstInbox.AccountId, firstInbox.Role,
            new DemoQuery(firstInbox.Id, "coastal")).Items);
    }

    [Fact]
    public void Reply_subjects_share_a_stable_conversation_id_across_folders()
    {
        var mailbox = new DemoMailbox(TimeProvider.System);
        var database = new CowlookDbContext(TimeProvider.System, demoMailbox: mailbox);
        var scope = new PrincipalScope(database.EnsureDevelopmentPrincipal("conversation-user"));
        var folders = database.GetFolders(scope);
        var inbox = folders.Single(folder => folder.Role == "inbox");
        var sent = folders.Single(folder => folder.Role == "sent");

        var received = Assert.Single(mailbox.Query(inbox.AccountId, inbox.Role,
            new DemoQuery(inbox.Id, "Weekly design review")).Items);
        var reply = Assert.Single(mailbox.Query(sent.AccountId, sent.Role,
            new DemoQuery(sent.Id, "Weekly design review")).Items);
        Assert.Equal(received.ConversationId, reply.ConversationId);
        Assert.False(string.IsNullOrWhiteSpace(received.ConversationId));
    }
}
