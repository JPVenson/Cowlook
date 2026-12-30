using System.Text;
using Cowlook.Core.Credentials;
using Cowlook.Core.Errors;
using Cowlook.Core.Mail;
using Cowlook.Providers.Imap;
using MailKit;
using MimeKit;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>The IMAP adapter against a real Dovecot (architecture/04, sections 6 and 8).</summary>
public sealed class ImapMailStoreTests(CowlookServer server)
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly string _me = $"{Guid.NewGuid():N}@example.test";

    private MailServer Mail => server.Mail;

    [Fact]
    public async Task The_folders_have_roles_counts_and_a_token_that_moves_with_every_change()
    {
        await using var store = await Mail.ConnectAsync(_me);
        await Mail.DeliverAsync(_me, "INBOX", MailServer.Letter("one"));
        var before = (await store.ListFoldersAsync(_token)).ToDictionary(folder => folder.Path);
        // cowlook makes the one for snoozed messages itself, when somebody needs it.
        Assert.Equal(FolderRoles.All.Except([FolderRoles.Snoozed]).Order(), before.Values.Select(folder => folder.SpecialUse!).Order());
        Assert.Equal((1, 1), (before["INBOX"].Total, before["INBOX"].Unread));

        await store.ChangeMarksAsync(new("INBOX", await ValidityAsync(store, "INBOX"), [1]), new(IsSeen: true), _token);
        var after = (await store.ListFoldersAsync(_token)).ToDictionary(folder => folder.Path);
        Assert.Equal((1, 0), (after["INBOX"].Total, after["INBOX"].Unread));
        Assert.NotEqual(before["INBOX"].ChangeToken, after["INBOX"].ChangeToken);
        Assert.Equal(before["Sent"].ChangeToken, after["Sent"].ChangeToken);
    }

    [Fact]
    public async Task The_server_knows_when_a_message_has_come_into_a_folder()
    {
        await Mail.DeliverAsync(_me, "INBOX", MailServer.Letter("one"));
        await using var store = await Mail.ConnectAsync(_me);
        var now = DateTimeOffset.UtcNow;
        Assert.Empty((await store.SearchStoredBeforeAsync("INBOX", await ValidityAsync(store, "INBOX"), now.AddDays(-2), _token))!);
        Assert.Equal([1], await store.SearchStoredBeforeAsync("INBOX", null, now.AddDays(2), _token));
    }

    [Fact]
    public async Task The_newest_messages_come_first_and_the_rest_in_steps()
    {
        await Mail.DeliverAsync(_me, "INBOX", [.. Enumerable.Range(1, 25).Select(number => MailServer.Letter($"Letter {number}"))]);
        await using var store = await Mail.ConnectAsync(_me);
        var head = await store.ReadChangesAsync("INBOX", null, 10, _token);
        Assert.Equal((10, 25, false), (head.Messages.Count, head.Total, head.IsReset));
        Assert.Equal((16, 26, false), (head.Cursor.CoveredFrom, head.Cursor.UidNext, head.Cursor.IsComplete));

        var older = await store.ReadOlderAsync("INBOX", head.Cursor, 10, _token);
        Assert.Equal((6, false), (older.Cursor.CoveredFrom, older.Cursor.IsComplete));
        var oldest = await store.ReadOlderAsync("INBOX", older.Cursor, 10, _token);
        Assert.True(oldest.Cursor.IsComplete);
        Assert.Equal(Enumerable.Range(1, 25).Select(number => $"Letter {number}").Order(),
            head.Messages.Concat(older.Messages).Concat(oldest.Messages).Select(message => message.Subject!).Order());
        Assert.All(head.Messages, message => Assert.Equal("Hello", message.Preview));
        Assert.All(older.Messages, message => Assert.Null(message.Preview));
    }

    [Fact]
    public async Task A_step_brings_arrivals_changed_marks_and_removals_of_other_programs()
    {
        var uids = await Mail.DeliverAsync(_me, "INBOX", MailServer.Letter("one"), MailServer.Letter("two"), MailServer.Letter("three"));
        await using var store = await Mail.ConnectAsync(_me);
        var first = await store.ReadChangesAsync("INBOX", null, 50, _token);
        Assert.True(first.Cursor.IsComplete);

        using (var other = await Mail.OpenAsync(_me))
        {
            await other.Inbox!.OpenAsync(FolderAccess.ReadWrite, _token);
            await other.Inbox.StoreAsync(new UniqueId(uids[0]), new StoreFlagsRequest(StoreAction.Add, MessageFlags.Flagged, ["Project"]), _token);
            await other.Inbox.StoreAsync(new UniqueId(uids[1]), new StoreFlagsRequest(StoreAction.Add, MessageFlags.Deleted), _token);
            await other.Inbox.ExpungeAsync([new(uids[1])], _token);
        }

        await Mail.DeliverAsync(_me, "INBOX", MailServer.Letter("four"));
        var second = await store.ReadChangesAsync("INBOX", first.Cursor, 50, _token);
        Assert.Equal("four", Assert.Single(second.Messages).Subject);
        Assert.Equal([uids[1]], second.Removed);
        var marks = Assert.Single(second.Marks, item => item.Uid == uids[0]).Marks;
        Assert.True(marks.IsFlagged);
        Assert.Equal(["project"], marks.Keywords);
        Assert.Equal(3, second.Total);

        var third = await store.ReadChangesAsync("INBOX", second.Cursor, 50, _token);
        Assert.Empty(third.Messages);
        Assert.Empty(third.Marks);
        Assert.Empty(third.Removed);
        Assert.Equal(second.Cursor, third.Cursor);
        Assert.Equal([uids[0], uids[2], uids[2] + 1], (await store.ReadMarksAsync("INBOX", third.Cursor, _token)).Select(item => item.Uid));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_server_that_tells_less_is_asked_for_more(bool hasChangeNumbers)
    {
        using var modest = new ModestServer(() => Mail.Imap, [.. ModestServer.Usual.Where(ability => !hasChangeNumbers || ability != "CONDSTORE")]);
        var uids = await Mail.DeliverAsync(_me, "INBOX", MailServer.Letter("one"), MailServer.Letter("two"), MailServer.Letter("three"));
        await using var store = await Mail.ConnectAsync(_me, modest.Endpoint);
        var before = (await store.ListFoldersAsync(_token)).ToDictionary(folder => folder.Path);
        Assert.Equal((3, 3, FolderRoles.Inbox), (before["INBOX"].Total, before["INBOX"].Unread, before["INBOX"].SpecialUse));
        var first = await store.ReadChangesAsync("INBOX", null, 50, _token);
        Assert.Equal(("Hello", 3, true), (first.Messages[0].Preview, first.Messages.Count, first.Cursor.IsComplete));

        using (var other = await Mail.OpenAsync(_me))
        {
            await other.Inbox!.OpenAsync(FolderAccess.ReadWrite, _token);
            await other.Inbox.StoreAsync(new UniqueId(uids[0]), new StoreFlagsRequest(StoreAction.Add, MessageFlags.Seen), _token);
            await other.Inbox.StoreAsync(new UniqueId(uids[1]), new StoreFlagsRequest(StoreAction.Add, MessageFlags.Deleted), _token);
            await other.Inbox.ExpungeAsync([new(uids[1])], _token);
        }

        await Mail.DeliverAsync(_me, "INBOX", MailServer.Letter("four"));
        Assert.NotEqual(before["INBOX"].ChangeToken, (await store.ListFoldersAsync(_token)).Single(folder => folder.Path == "INBOX").ChangeToken);
        var second = await store.ReadChangesAsync("INBOX", first.Cursor, 50, _token);
        Assert.Equal("four", Assert.Single(second.Messages).Subject);
        Assert.Equal((false, hasChangeNumbers, 3), (second.TellsRemovals, second.TellsMarks, second.Total));
        Assert.Equal(hasChangeNumbers ? [uids[0]] : Array.Empty<long>(), second.Marks.Select(item => item.Uid));

        // Moving works in several steps then, and the new place is found by looking.
        await store.MoveAsync(new("INBOX", second.Cursor.UidValidity, [uids[0]]), "Archive", _token);
        Assert.Equal((2, 1), (await Mail.CountAsync(_me, "INBOX"), await Mail.CountAsync(_me, "Archive")));
        await store.DeleteAsync(new("INBOX", second.Cursor.UidValidity, [uids[2]]), _token);
        Assert.Equal(1, await Mail.CountAsync(_me, "INBOX"));
    }

    [Fact]
    public async Task A_server_that_keeps_every_folder_below_the_inbox_shows_them_and_gets_new_ones_there()
    {
        using var modest = new ModestServer(() => Mail.Imap, [.. ModestServer.Usual, "SPECIAL-USE"]) { KeepsAllBelowInbox = true };
        await using var store = await Mail.ConnectAsync(_me, modest.Endpoint);
        Assert.Equal("INBOX/Gesendet", await store.CreateFolderAsync(null, "Gesendet", _token));
        Assert.Equal("INBOX/Gesendet/2025", await store.CreateFolderAsync("INBOX/Gesendet", "2025", _token));
        await Mail.DeliverAsync(_me, "INBOX", MailServer.Letter("one"));
        var folders = await store.ListFoldersAsync(_token);
        Assert.Equal([("INBOX", null), ("INBOX/Gesendet", "INBOX"), ("INBOX/Gesendet/2025", "INBOX/Gesendet")], folders.Select(folder => (folder.Path, folder.ParentPath)).Order());
        Assert.Equal((FolderRoles.Inbox, 1), folders.Where(folder => folder.Path == "INBOX").Select(folder => (folder.SpecialUse, folder.Total)).Single());
    }

    [Fact]
    public async Task Many_arrivals_come_in_steps_and_none_is_lost()
    {
        await using var store = await Mail.ConnectAsync(_me);
        var step = await store.ReadChangesAsync("INBOX", null, 50, _token);
        await Mail.DeliverAsync(_me, "INBOX", [.. Enumerable.Range(1, 12).Select(number => MailServer.Letter($"Letter {number}"))]);
        var subjects = new List<string>();
        do
        {
            step = await store.ReadChangesAsync("INBOX", step.Cursor, 5, _token);
            subjects.AddRange(step.Messages.Select(message => message.Subject!));
        }
        while (step.HasMore);

        Assert.Equal(Enumerable.Range(1, 12).Select(number => $"Letter {number}"), subjects);
    }

    [Fact]
    public async Task A_folder_that_was_made_anew_starts_over_and_old_numbers_are_refused()
    {
        await using var store = await Mail.ConnectAsync(_me);
        Assert.Equal("Work", await store.CreateFolderAsync(null, "Work", _token));
        await Mail.DeliverAsync(_me, "Work", MailServer.Letter("old"));
        var old = await store.ReadChangesAsync("Work", null, 50, _token);

        using (var other = await Mail.OpenAsync(_me))
        {
            await (await other.GetFolderAsync("Work", _token)).DeleteAsync(_token);
            await Task.Delay(1100, _token); // Dovecot derives the new number from the second.
            await other.GetFolder(other.PersonalNamespaces[0]).CreateAsync("Work", true, _token);
        }

        await Mail.DeliverAsync(_me, "Work", MailServer.Letter("new"));
        var step = await store.ReadChangesAsync("Work", old.Cursor, 50, _token);
        Assert.True(step.IsReset);
        Assert.Equal("new", Assert.Single(step.Messages).Subject);
        await Assert.ThrowsAsync<FolderChangedException>(() => store.DeleteAsync(new("Work", old.Cursor.UidValidity, [1]), _token));
        await store.DeleteFolderAsync("Work", _token);
        await Assert.ThrowsAsync<FolderChangedException>(() => store.ReadChangesAsync("Work", step.Cursor, 50, _token));
        Assert.True(store.IsConnected);
    }

    [Fact]
    public async Task Moving_and_copying_tell_the_new_numbers()
    {
        var uids = await Mail.DeliverAsync(_me, "INBOX", MailServer.Letter("one"), MailServer.Letter("two"));
        await using var store = await Mail.ConnectAsync(_me);
        var validity = await ValidityAsync(store, "INBOX");
        var copied = await store.CopyAsync(new("INBOX", validity, [uids[0]]), "Archive", _token);
        var moved = await store.MoveAsync(new("INBOX", validity, [uids[0], uids[1], 999]), "Archive", _token);
        Assert.Equal([uids[0]], copied.NewUids.Keys);
        Assert.Equal([uids[0], uids[1]], moved.NewUids.Keys.Order());
        var archive = await store.ReadChangesAsync("Archive", null, 50, _token);
        Assert.Equal(moved.UidValidity, archive.Cursor.UidValidity);
        Assert.Equal(["one", "one", "two"], archive.Messages.Select(message => message.Subject).Order());
        Assert.Equal("two", Assert.Single(await store.ReadMessagesAsync(new("Archive", moved.UidValidity!.Value, [moved.NewUids[uids[1]]]), true, _token)).Subject);

        await store.DeleteAsync(new("Archive", moved.UidValidity.Value, [moved.NewUids[uids[1]]]), _token);
        Assert.Equal(2, (await store.ReadChangesAsync("Archive", archive.Cursor, 50, _token)).Total);
        Assert.Equal(0, (await store.ReadChangesAsync("INBOX", null, 50, _token)).Total);
    }

    [Fact]
    public async Task A_message_is_described_as_its_sender_wrote_it()
    {
        var letter = MailServer.Letter("Re: \u202Eevil\u202C  subject", "First line\r\nsecond line", "\"Carter, Ben\" <ben@example.org>", "me@example.test, Anna <anna@example.test>");
        letter.Cc.Add(MailboxAddress.Parse("cc@example.test"));
        letter.ReplyTo.Add(MailboxAddress.Parse("answers@example.org"));
        letter.InReplyTo = "earlier@example.org";
        letter.References.AddRange(["first@example.org", "earlier@example.org"]);
        letter.Headers.Add("X-Priority", "1 (Highest)");
        letter.Body = new Multipart("mixed")
        {
            letter.Body!,
            new MimePart("application", "pdf") { FileName = "Plan.pdf", ContentDisposition = new(ContentDisposition.Attachment), Content = new MimeContent(new MemoryStream([1, 2, 3])) }
        };
        var picture = MailServer.Letter("Picture");
        picture.Body = new MultipartRelated
        {
            new TextPart("html") { Text = "<p>Look</p><img src=\"cid:logo\">" },
            new MimePart("image", "png") { ContentId = "logo", ContentDisposition = new(ContentDisposition.Inline), Content = new MimeContent(new MemoryStream([1])) }
        };
        var invitation = MailServer.Letter("Lunch");
        var calendar = new TextPart("calendar") { Text = "BEGIN:VCALENDAR\r\nEND:VCALENDAR\r\n" };
        calendar.ContentType.Parameters["method"] = "request";
        invitation.Body = new MultipartAlternative { new TextPart("plain") { Text = "Lunch?" }, calendar };
        await Mail.DeliverAsync(_me, "INBOX", letter, picture, invitation);

        await using var store = await Mail.ConnectAsync(_me);
        var messages = (await store.ReadChangesAsync("INBOX", null, 50, _token)).Messages.OrderBy(message => message.Uid).ToArray();
        var first = messages[0];
        Assert.Equal(("Re: evil subject", new("Carter, Ben", "ben@example.org")), (first.Subject, first.From));
        Assert.Equal([new(null, "me@example.test"), new("Anna", "anna@example.test")], first.To);
        Assert.Equal(("cc@example.test", "answers@example.org"), (Assert.Single(first.Cc).Address, Assert.Single(first.ReplyTo).Address));
        Assert.Equal((letter.MessageId, "earlier@example.org"), (first.MessageId, first.InReplyTo));
        Assert.Equal(["first@example.org", "earlier@example.org"], first.References);
        Assert.Equal((true, null, 1, "First line second line"), (first.HasAttachments, first.InvitationMethod, first.Importance, first.Preview));
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero), first.ReceivedAt);
        Assert.False(first.Marks.IsSeen);
        Assert.Equal(["Plan.pdf"], first.Files);
        Assert.Empty(messages[1].Files!);
        Assert.False(messages[1].HasAttachments);
        Assert.Equal((false, "REQUEST"), (messages[2].HasAttachments, messages[2].InvitationMethod));

        using var content = new MemoryStream();
        await store.ReadContentAsync("INBOX", await ValidityAsync(store, "INBOX"), first.Uid, content, _token);
        Assert.Contains("Plan.pdf", Encoding.ASCII.GetString(content.ToArray()), StringComparison.Ordinal);
        Assert.False((await store.ReadChangesAsync("INBOX", null, 50, _token)).Messages.Single(message => message.Uid == first.Uid).Marks.IsSeen);
    }

    [Fact]
    public async Task Marks_are_added_and_taken_away_without_touching_those_of_other_programs()
    {
        var uids = await Mail.DeliverAsync(_me, "INBOX", MailServer.Letter("one"));
        using (var other = await Mail.OpenAsync(_me))
        {
            await other.Inbox!.OpenAsync(FolderAccess.ReadWrite, _token);
            await other.Inbox.StoreAsync(new UniqueId(uids[0]), new StoreFlagsRequest(StoreAction.Add, MessageFlags.Answered, ["Project"]), _token);
        }

        await using var store = await Mail.ConnectAsync(_me);
        var location = new RemoteLocation("INBOX", await ValidityAsync(store, "INBOX"), [uids[0]]);
        await store.ChangeMarksAsync(location, new(IsSeen: true, IsFlagged: true, IsPinned: true, IsForwarded: true), _token);
        var marks = Assert.Single((await store.ReadChangesAsync("INBOX", null, 50, _token)).Messages).Marks;
        Assert.Equal((true, true, true, true, true), (marks.IsSeen, marks.IsFlagged, marks.IsPinned, marks.IsForwarded, marks.IsAnswered));
        await store.ChangeMarksAsync(location, new(IsSeen: false, IsPinned: false), _token);
        marks = Assert.Single((await store.ReadChangesAsync("INBOX", null, 50, _token)).Messages).Marks;
        Assert.Equal((false, true, false), (marks.IsSeen, marks.IsFlagged, marks.IsPinned));
        Assert.Equal(["$forwarded", "project"], marks.Keywords);
    }

    [Fact]
    public async Task Folders_are_created_moved_and_deleted_and_repeating_does_no_harm()
    {
        await using var store = await Mail.ConnectAsync(_me);
        Assert.Equal("Projects", await store.CreateFolderAsync(null, "Projects", _token));
        Assert.Equal("Projects", await store.CreateFolderAsync(null, "Projects", _token));
        Assert.Equal("Projects/Übersicht", await store.CreateFolderAsync("Projects", "Übersicht", _token));
        Assert.Equal("Archive/Overview", await store.MoveFolderAsync("Projects/Übersicht", "Archive", "Overview", _token));
        var folder = Assert.Single(await store.ListFoldersAsync(_token), folder => folder.Name == "Overview");
        Assert.Equal(("Archive/Overview", "Archive"), (folder.Path, folder.ParentPath));
        await store.CreateFolderAsync("Archive/Overview", "Below", _token);
        await store.DeleteFolderAsync("Archive/Overview", _token);
        Assert.DoesNotContain(await store.ListFoldersAsync(_token), folder => folder.Path.StartsWith("Archive/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Words_are_found_in_the_body()
    {
        var uids = await Mail.DeliverAsync(_me, "INBOX", MailServer.Letter("one", "The quick brown fox"), MailServer.Letter("two", "A lazy dog"), MailServer.Letter("three", "quick dog"));
        await using var store = await Mail.ConnectAsync(_me);
        Assert.Equal([uids[2], uids[0]], await store.SearchAsync("INBOX", "quick", 10, _token));
        Assert.Equal([uids[2]], await store.SearchAsync("INBOX", "dog quick", 10, _token));
        Assert.Equal([uids[2]], await store.SearchAsync("INBOX", "quick", 1, _token));
        Assert.Equal(3, (await store.ListUidsAsync("INBOX", onlyUnread: true, _token)).Count);
    }

    [Fact]
    public async Task A_draft_is_stored_with_its_marks_and_its_place_is_told()
    {
        await using var store = await Mail.ConnectAsync(_me);
        using var draft = new MemoryStream();
        var letter = MailServer.Letter("Unfinished");
        letter.Headers.Add("X-Cowlook-Draft", "0123.4");
        await letter.WriteToAsync(draft, _token);
        draft.Position = 0;
        var place = await store.AppendAsync("Drafts", draft, isDraft: true, DateTimeOffset.UtcNow, _token);
        var step = await store.ReadChangesAsync("Drafts", null, 50, _token);
        var message = Assert.Single(step.Messages);
        Assert.Equal((step.Cursor.UidValidity, message.Uid), (place.UidValidity!.Value, place.Uid!.Value));
        Assert.Equal((true, true, "0123.4"), (message.Marks.IsDraft, message.Marks.IsSeen, message.DraftKey));
    }

    [Fact]
    public async Task Waiting_ends_with_the_next_message_or_with_its_limit()
    {
        await using var store = await Mail.ConnectAsync(_me);

        // The first call only begins to watch. What came before it was not seen, so it counts as a change.
        Assert.True(await store.WaitForChangeAsync(TimeSpan.FromSeconds(20), _token));
        Assert.False(await store.WaitForChangeAsync(TimeSpan.FromMilliseconds(200), _token));
        var wait = store.WaitForChangeAsync(TimeSpan.FromSeconds(20), _token);
        await Mail.DeliverAsync(_me, "INBOX", MailServer.Letter("one"));
        Assert.True(await wait);
        Assert.True(store.IsConnected);
        Assert.Equal(1, (await store.ReadChangesAsync("INBOX", null, 50, _token)).Total);
    }

    [Fact]
    public async Task Refused_and_unreachable_are_different_answers()
    {
        await using var refused = Mail.Open();
        await Assert.ThrowsAsync<CredentialRefusedException>(() => refused.ConnectAsync(new BackEndCredential(_me, "wrong", "test", "mail"), _token));
        Assert.False(refused.IsConnected);
        await using var unreachable = Mail.Open(new("127.0.0.1", 1));
        await Assert.ThrowsAsync<BackEndUnavailableException>(() => unreachable.ConnectAsync(new BackEndCredential(_me, "x", "test", "mail"), _token));

        // A password belongs to one server. Without that one it goes nowhere.
        await using var gone = Mail.Open();
        await Assert.ThrowsAsync<BackEndUnavailableException>(() => gone.ConnectAsync(new BackEndCredential(_me, MailServer.Password, "test", "another"), _token));
        await Assert.ThrowsAsync<BackEndUnavailableException>(() => unreachable.ListFoldersAsync(_token));
    }

    private async Task<long> ValidityAsync(Core.Mail.IMailStore store, string path) => (await store.ReadChangesAsync(path, null, 1, _token)).Cursor.UidValidity;
}
