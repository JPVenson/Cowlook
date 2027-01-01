using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>A row is drawn again only if it looks different. If this missed a change, people would see an old row.</summary>
public sealed class RowLookTests
{
    private static readonly Guid Id = Guid.CreateVersion7();

    [Fact]
    public void The_same_answer_twice_looks_the_same() => Assert.True(RowLook.IsSame(Row(), Row()));

    [Fact]
    public void Every_change_is_seen()
    {
        var row = Row();
        MessageRow[] others =
        [
            row with { RowId = Guid.CreateVersion7() }, row with { Thread = null }, row with { Thread = row.Thread! with { UnreadCount = 2 } }, row with { Thread = row.Thread with { Senders = ["Ben", "Ann"] } },
            With(message => message with { IsUnread = false }), With(message => message with { IsFlagged = true }), With(message => message with { Preview = "Later" }), With(message => message with { Subject = "Other" }),
            With(message => message with { To = [new("Dana", "dana@example.org")] }), With(message => message with { Categories = ["work", "home"] }), With(message => message with { Categories = [] }),
            With(message => message with { Files = ["b.pdf"] }), With(message => message with { Files = null }), With(message => message with { IsAnswered = true })
        ];
        Assert.All(others, other => Assert.False(RowLook.IsSame(row, other) || RowLook.IsSame(other, row), $"{other}"));

        MessageRow With(Func<MessageSummary, MessageSummary> change) => row with { Message = change(row.Message) };
    }

    private static MessageRow Row() => new(Id, new(Id, Id, Id, Id, "mail", "Plan", new("Ann", "ann@example.org"), [new("Ben", "ben@example.org")], 1, DateTimeOffset.UnixEpoch, null, 100, "Hello", IsUnread: true,
        IsFlagged: false, IsPinned: false, IsAnswered: false, IsForwarded: false, IsDraft: false, "normal", HasAttachments: true, HasInvitation: false, ["work"], ["a.pdf"]),
        new(2, 3, 1, ["Ann", "Ben"], HasAttachments: true, HasInvitation: false, IsFlagged: false, IsPinned: false, "normal", DateTimeOffset.UnixEpoch));
}
