using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Development;
using Xunit;

namespace Cowlook.Tests;

public sealed class DevelopmentMailboxTests
{
    private readonly TestClock _clock = new();
    private readonly DevelopmentMailboxRepository _mailbox;
    private readonly AccountId _first = AccountId.New();
    private readonly AccountId _second = AccountId.New();

    public DevelopmentMailboxTests() => _mailbox = new(_clock);

    [Fact]
    public void An_action_changes_only_the_account_it_names()
    {
        var before = _mailbox.Count(_first, "inbox");
        Assert.True(Coastal(_first).IsUnread);

        Assert.Equal(1, _mailbox.Apply(_first, "inbox", [Coastal(_first).Id], "read").Changed);

        Assert.False(Coastal(_first).IsUnread);
        Assert.True(Coastal(_second).IsUnread);
        Assert.Equal(before with { Unread = before.Unread - 1 }, _mailbox.Count(_first, "inbox"));
    }

    [Theory]
    [InlineData("archive")]
    [InlineData("trash")]
    [InlineData("junk")]
    public void A_move_updates_both_folders(string target)
    {
        var (inbox, other) = (_mailbox.Count(_first, "inbox"), _mailbox.Count(_first, target));
        _mailbox.Apply(_first, "inbox", [Coastal(_first).Id], target);
        Assert.Empty(_mailbox.Query(_first, "inbox", "coastal", "all"));
        Assert.Single(_mailbox.Query(_first, target, "coastal", "all"));
        Assert.Equal(inbox.Total - 1, _mailbox.Count(_first, "inbox").Total);
        Assert.Equal(other.Total + 1, _mailbox.Count(_first, target).Total);
    }

    [Fact]
    public void Undo_restores_the_messages_once()
    {
        var original = Coastal(_first);
        var token = _mailbox.Apply(_first, "inbox", [original.Id], "archive").UndoToken!;
        Assert.Equal(1, _mailbox.Undo(_first, token));
        Assert.Equal(original, Coastal(_first));
        Assert.Equal(0, _mailbox.Undo(_first, token));
    }

    [Fact]
    public void Another_account_can_neither_use_nor_spend_an_undo_token()
    {
        var token = _mailbox.Apply(_first, "inbox", [Coastal(_first).Id], "pin").UndoToken!;
        Assert.Equal(0, _mailbox.Undo(_second, token));
        Assert.True(Coastal(_first).IsPinned);
        Assert.Equal(1, _mailbox.Undo(_first, token));
        Assert.False(Coastal(_first).IsPinned);
    }

    [Fact]
    public void An_undo_token_expires_after_ten_minutes()
    {
        var token = _mailbox.Apply(_first, "inbox", [Coastal(_first).Id], "pin").UndoToken!;
        _clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(0, _mailbox.Undo(_first, token));
    }

    [Fact]
    public void A_message_that_is_not_in_the_folder_is_left_alone()
    {
        Assert.Equal(new DevelopmentActionDto(0, null), _mailbox.Apply(_first, "sent", [Coastal(_first).Id], "trash"));
        Assert.Single(_mailbox.Query(_first, "inbox", "coastal", "all"));
    }

    [Fact]
    public void Filters_and_pins_decide_what_is_listed_first()
    {
        Assert.All(_mailbox.Query(_first, "inbox", "", "unread"), message => Assert.True(message.IsUnread));
        Assert.All(_mailbox.Query(_first, "inbox", "", "flagged"), message => Assert.True(message.IsFlagged));
        var oldest = _mailbox.Query(_first, "inbox", "", "all")[^1];
        _mailbox.Apply(_first, "inbox", [oldest.Id], "pin");
        Assert.Equal(oldest.Id, _mailbox.Query(_first, "inbox", "", "all")[0].Id);
    }

    [Fact]
    public void A_reply_shares_the_conversation_of_its_subject()
    {
        var received = Assert.Single(_mailbox.Query(_first, "inbox", "Weekly design review", "all"));
        var reply = Assert.Single(_mailbox.Query(_first, "sent", "Weekly design review", "all"));
        Assert.NotEqual(received.Subject, reply.Subject);
        Assert.Equal(received.ConversationId, reply.ConversationId);
    }

    private DevelopmentMessageDto Coastal(AccountId account) =>
        Assert.Single(_mailbox.Query(account, "inbox", "COASTAL", "all"));
}
