using System.Net;
using System.Net.Http.Json;
using Cowlook.Contracts;
using Cowlook.Core.Mail;
using Cowlook.Persistence;
using Cowlook.Persistence.Repositories;
using Cowlook.Server.Services.Mail;
using Cowlook.Server.Services.Sync;
using MailKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>From the mail server through engine and store to the API, and back (architecture/04, sections 8 and 10).</summary>
public sealed class MailboxTests(CowlookServer server)
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_long_folder_is_complete_after_a_while_and_every_part_of_the_list_fits_the_others()
    {
        var user = await TestUser.SignInAsync(server, [.. Enumerable.Range(1, 620).Select(number => MailServer.Letter($"Letter {number:000}"))]);
        using var browser = user.OpenBrowser(server);
        var inbox = await FolderAsync(browser, "inbox");
        Assert.Equal((620, 620), (inbox.Total, inbox.Unread));
        var first = await QueryAsync(browser, new(new([inbox.Id]), Limit: 100));
        Assert.Equal((620, 0, true), (first.Total, first.Position, first.IsComplete));
        Assert.Equal("Letter 620", first.Items[0].Message.Subject);
        var last = await QueryAsync(browser, new(new([inbox.Id]), Position: 600, Limit: 100));
        Assert.Equal((first.QueryState, 20, "Letter 001"), (last.QueryState, last.Items.Count, last.Items[^1].Message.Subject));

        var anchor = await QueryAsync(browser, new(new([inbox.Id]), AnchorId: last.Items[0].RowId, AnchorOffset: -1, Limit: 3));
        Assert.Equal((true, 599, "Letter 021"), (anchor.AnchorFound, anchor.Position, anchor.Items[0].Message.Subject));
        var lost = await QueryAsync(browser, new(new([inbox.Id]), AnchorId: Guid.NewGuid(), Position: 5, Limit: 1));
        Assert.Equal((false, 5), (lost.AnchorFound, lost.Position));

        // Old mail was stored without a preview. Looking at it fetches one.
        for (var attempt = 0; attempt < 50 && last.Items.Any(row => row.Message.Preview is null); attempt++)
        {
            await Task.Delay(100, _token);
            last = await QueryAsync(browser, new(new([inbox.Id]), Position: 600, Limit: 100));
        }

        Assert.All(last.Items, row => Assert.Equal("Hello", row.Message.Preview));
    }

    [Fact]
    public async Task Conversations_form_whatever_the_order_of_arrival()
    {
        var (first, second, third) = (MailServer.Letter("Plan"), MailServer.Letter("AW: Plan"), MailServer.Letter("Re: Plan"));
        second.InReplyTo = first.MessageId;
        third.InReplyTo = second.MessageId;
        third.References.AddRange([second.MessageId!]);
        var other = MailServer.Letter("Another plan");
        other.InReplyTo = first.MessageId;

        // The last answer arrives first, and the one in the middle connects the two ends.
        var user = await TestUser.SignInAsync(server, third);
        await user.DeliverAsync(server, "INBOX", first);
        using var browser = user.OpenBrowser(server);
        var inbox = await FolderAsync(browser, "inbox");
        Assert.Equal(2, (await QueryAsync(browser, new(new([inbox.Id]), CollapseThreads: true))).Total);
        await user.DeliverAsync(server, "Archive", second);
        await user.DeliverAsync(server, "INBOX", other);

        var window = await QueryAsync(browser, new(new([inbox.Id]), CollapseThreads: true));
        Assert.Equal(2, window.Total);
        var row = window.Items.Single(row => row.Thread!.TotalCount == 3);
        Assert.Equal((2, 2), (row.Thread!.MessageCount, row.Thread.UnreadCount));
        var thread = await browser.GetFromJsonAsync($"api/v1/threads/{row.RowId}", Contract.ThreadResponse, _token);
        Assert.Equal(3, thread!.Messages.Count);
        Assert.Contains(window.Items, row => row.Message.Subject == "Another plan" && row.Thread!.TotalCount == 1);
    }

    [Fact]
    public async Task A_folder_renamed_by_another_program_keeps_its_id_and_its_messages()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        using var other = await MailServer.Current.OpenAsync(user.Address);
        var root = other.GetFolder(other.PersonalNamespaces[0]);
        var plans = (await root.CreateAsync("Plans", isMessageFolder: true, _token))!;
        await plans.CreateAsync("Harbour", isMessageFolder: true, _token);
        await user.DeliverAsync(server, $"Plans{plans.DirectorySeparator}Harbour", MailServer.Letter("Quay"));
        var before = await browser.GetFromJsonAsync("api/v1/folders", Contract.FolderListResponse, _token);
        var harbour = before!.Items.Single(folder => folder.Name == "Harbour");
        var message = (await QueryAsync(browser, new(new([harbour.Id])))).Items[0].Message.Id;

        await plans.RenameAsync(root, "Projects", _token);
        await user.SynchronizeAsync(server);
        var after = (await browser.GetFromJsonAsync("api/v1/folders", Contract.FolderListResponse, _token))!.Items;
        Assert.Equal("Projects", after.Single(folder => folder.Id == harbour.ParentId).Name);
        Assert.Equal(harbour.ParentId, after.Single(folder => folder.Id == harbour.Id).ParentId);
        Assert.DoesNotContain(after, folder => folder.Name == "Plans");
        Assert.Equal(message, (await QueryAsync(browser, new(new([harbour.Id])))).Items[0].Message.Id);
    }

    [Fact]
    public async Task A_folder_somebody_shares_is_read_as_soon_as_it_is_opened()
    {
        var (owner, guest) = (await TestUser.SignInAsync(server), await TestUser.SignInAsync(server));
        using (var program = await MailServer.Current.OpenAsync(owner.Address))
        {
            var folder = (await program.GetFolder(program.PersonalNamespaces[0]).CreateAsync("Team", isMessageFolder: true, _token))!;
            await folder.AddAccessRightsAsync(guest.Address, new MailKit.AccessRights("lrswite"), _token);
        }

        await owner.DeliverAsync(server, "Team", MailServer.Letter("For everybody"));

        // Dovecot looks for what others share when somebody connects, so a new share appears with the next connection.
        server.Services.GetRequiredService<IMailboxEngine>().Drop(guest.Account);
        await guest.SynchronizeAsync(server);
        using var browser = guest.OpenBrowser(server);
        var shared = Assert.Single(await FoldersAsync(browser), folder => folder is { Name: "Team", IsShared: true });
        Assert.Equal(1, shared.Total);

        // Nothing is read ahead. The first look into the folder fetches it.
        var window = await QueryAsync(browser, new(new([shared.Id])));
        Assert.Equal((0, false), (window.Total, window.IsComplete));
        for (var attempt = 0; attempt < 100 && window.Total == 0; attempt++)
        {
            await Task.Delay(100, _token);
            window = await QueryAsync(browser, new(new([shared.Id])));
        }

        Assert.Equal("For everybody", Assert.Single(window.Items).Message.Subject);

        // From then on it is followed like the others.
        await owner.DeliverAsync(server, "Team", MailServer.Letter("One more"));
        await guest.SynchronizeAsync(server);
        Assert.Equal(2, (await QueryAsync(browser, new(new([shared.Id])))).Total);
    }

    [Fact]
    public async Task Labels_are_stored_at_the_mail_server_where_other_programs_see_them()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("Plan"), MailServer.Letter("Other"));
        using var browser = user.OpenBrowser(server);
        var inbox = await FolderAsync(browser, "inbox");
        var plan = (await QueryAsync(browser, new(new([inbox.Id])))).Items.Single(row => row.Message.Subject == "Plan").Message;
        await ApplyAsync(browser, new([plan.Id], SourceFolderId: inbox.Id), new("categorize", true, Category: "$label1"));
        await ApplyAsync(browser, new([plan.Id], SourceFolderId: inbox.Id), new("categorize", true, Category: "team-harbour"));
        using (var program = await MailServer.Current.OpenAsync(user.Address))
        {
            await program.Inbox!.OpenAsync(FolderAccess.ReadWrite, _token);
            var found = await program.Inbox.SearchAsync(MailKit.Search.SearchQuery.HasKeyword("$label1").And(MailKit.Search.SearchQuery.HasKeyword("team-harbour")), _token);
            await program.Inbox.RemoveFlagsAsync(found.Single(), MessageFlags.None, new HashSet<string> { "team-harbour" }, silent: true, _token);
        }

        await user.SynchronizeAsync(server);
        var labelled = await QueryAsync(browser, new(new([inbox.Id]), new(Category: "$label1")));
        Assert.Equal(["$label1"], Assert.Single(labelled.Items).Message.Categories);
        await ApplyAsync(browser, new([plan.Id], SourceFolderId: inbox.Id), new("categorize", false, Category: "$label1"));
        Assert.Equal(0, (await QueryAsync(browser, new(new([inbox.Id]), new(Category: "$label1")))).Total);
    }

    [Fact]
    public async Task A_message_put_off_comes_back_on_top_unread_and_with_its_marks()
    {
        var clock = new TestClock();
        await using var host = server.StartAnother(await server.CreateDatabaseAsync(), clock);
        var user = await TestUser.SignInAsync(host, MailServer.Letter("Later"), MailServer.Letter("Newer"), MailServer.Letter("Taken back"));
        using var browser = user.OpenBrowser(host);
        var inbox = await FolderAsync(browser, "inbox");
        var rows = (await QueryAsync(browser, new(new([inbox.Id])))).Items.ToDictionary(row => row.Message.Subject!, row => row.Message.Id);
        await ApplyAsync(browser, new([rows["Later"]], SourceFolderId: inbox.Id), new("setFlagged", true));
        await ApplyAsync(browser, new([rows["Later"]], SourceFolderId: inbox.Id), new("setRead", true));
        var answer = await ApplyAsync(browser, new([rows["Later"], rows["Taken back"]], SourceFolderId: inbox.Id), new("snooze", Until: clock.GetUtcNow().AddHours(3)));

        // The folder was made for this, and the messages still have their ids, so the step can be taken back.
        Assert.All(answer.Results, result => Assert.NotNull(result.FolderId));
        await user.SynchronizeAsync(host);
        var waiting = await FolderAsync(browser, "snoozed");
        Assert.Equal(["Newer"], await SubjectsAsync(inbox));
        Assert.Equal(["Later", "Taken back"], (await SubjectsAsync(waiting)).Order());
        await ApplyAsync(browser, new([(await QueryAsync(browser, new(new([waiting.Id]), new(Subject: "Taken back")))).Items[0].Message.Id], SourceFolderId: waiting.Id), new("move", FolderId: inbox.Id));

        var worker = host.Services.GetRequiredService<SnoozeWorker>();
        await worker.RunAsync(_token);
        Assert.Equal(["Later"], await SubjectsAsync(waiting));
        clock.Advance(TimeSpan.FromHours(3));

        // Three hours without a sign of life, and the engine lets go of the mailbox in the middle of this.
        host.Services.GetRequiredService<IMailboxEngine>().NotePresence(user.Scope);
        await worker.RunAsync(_token);
        await user.SynchronizeAsync(host);
        Assert.Empty(await SubjectsAsync(waiting));
        var items = (await QueryAsync(browser, new(new([inbox.Id])))).Items;
        Assert.Equal(["Later", "Newer", "Taken back"], items.Select(row => row.Message.Subject).Order());
        Assert.Equal(("Later", true, true), (items[0].Message.Subject, items[0].Message.IsUnread, items[0].Message.IsFlagged));

        async Task<IReadOnlyList<string?>> SubjectsAsync(FolderSummary folder) => [.. (await QueryAsync(browser, new(new([folder.Id])))).Items.Select(row => row.Message.Subject)];
    }

    [Fact]
    public async Task A_message_is_found_by_the_name_of_its_file()
    {
        MimeMessage With(string subject, params string[] names)
        {
            var letter = MailServer.Letter(subject);
            letter.Body = new Multipart("mixed") { letter.Body! };
            foreach (var name in names)
            {
                ((Multipart)letter.Body).Add(new MimePart("application", "pdf") { FileName = name, ContentDisposition = new(ContentDisposition.Attachment), Content = new MimeContent(new MemoryStream([1])) });
            }

            return letter;
        }

        var user = await TestUser.SignInAsync(server, With("Quay", "Übersicht 100%.pdf", "Photo.png"), With("Pier", "photo-2.pdf"), With("Nothing"));
        using var browser = user.OpenBrowser(server);
        var inbox = await FolderAsync(browser, "inbox");
        Assert.Equal<string[]>(["Quay"], await SubjectsAsync(new(FileName: "ÜBERSICHT")));
        Assert.Equal<string[]>(["Quay"], await SubjectsAsync(new(FileName: "100%")));
        Assert.Equal<string[]>(["Quay"], await SubjectsAsync(new(FileName: "photo.")));
        Assert.Empty(await SubjectsAsync(new(FileName: "photo_2")));
        Assert.Equal<string[]>(["Pier", "Quay"], await SubjectsAsync(new(Text: "photo")));
        Assert.Equal<string[]>(["Quay"], await SubjectsAsync(new(Text: "ubersicht quay")));
        var rows = (await QueryAsync(browser, new(new([inbox.Id])))).Items.ToDictionary(row => row.Message.Subject!, row => row.Message.Files);
        Assert.Equal(["Übersicht 100%.pdf", "Photo.png"], rows["Quay"]!);
        Assert.Null(rows["Nothing"]);

        async Task<string[]> SubjectsAsync(MessageFilter filter) => [.. (await QueryAsync(browser, new(new([inbox.Id]), filter, new("subject", Descending: false)))).Items.Select(row => row.Message.Subject!)];
    }

    [Fact]
    public async Task Filters_searches_and_orders_work_on_the_whole_folder()
    {
        var (big, flagged, mine) = (MailServer.Letter("Zebra", new string('x', 5000), "Älice <a@example.org>"), MailServer.Letter("apple", from: "bob@example.org"), MailServer.Letter("Mango"));
        var user = await TestUser.SignInAsync(server, big, flagged);
        mine.To.Clear();
        mine.To.Add(MailboxAddress.Parse(user.Address));
        mine.Importance = MessageImportance.High;
        await user.DeliverAsync(server, "INBOX", mine);
        using var browser = user.OpenBrowser(server);
        var inbox = await FolderAsync(browser, "inbox");
        var rows = (await QueryAsync(browser, new(new([inbox.Id])))).Items.ToDictionary(row => row.Message.Subject!, row => row.RowId);
        await ApplyAsync(browser, new([rows["apple"]]), new("setFlagged", true));
        await ApplyAsync(browser, new([rows["apple"], rows["Zebra"]]), new("setRead", true));
        await ApplyAsync(browser, new([rows["Zebra"]]), new("setPinned", true));

        Assert.Equal<string[]>(["apple"], await SubjectsAsync(new(IsFlagged: true)));
        Assert.Equal<string[]>(["Mango"], await SubjectsAsync(new(IsUnread: true)));
        Assert.Equal<string[]>(["Mango"], await SubjectsAsync(new(IsToMe: true)));
        Assert.Equal<string[]>(["Mango"], await SubjectsAsync(new(IsImportant: true)));
        Assert.Equal<string[]>(["Zebra"], await SubjectsAsync(new(IsPinned: true)));
        Assert.Equal<string[]>(["Zebra"], await SubjectsAsync(new(MinSize: 4000)));
        Assert.Equal<string[]>(["Zebra"], await SubjectsAsync(new(Text: "ALICE zeb")));
        Assert.Equal<string[]>(["apple"], await SubjectsAsync(new(From: "bob@")));
        Assert.Empty(await SubjectsAsync(new(Text: "100%")));
        Assert.Equal<string[]>(["Zebra", "apple", "Mango"], await SubjectsAsync(null));
        Assert.Equal<string[]>(["apple", "Mango", "Zebra"], await SubjectsAsync(null, new(PinnedFirst: false)));
        Assert.Equal<string[]>(["apple", "Mango", "Zebra"], await SubjectsAsync(null, new("subject", Descending: false, PinnedFirst: false)));
        Assert.Equal("Zebra", (await SubjectsAsync(null, new("size", PinnedFirst: false)))[0]);
        Assert.Equal("Mango", (await SubjectsAsync(null, new("importance", PinnedFirst: false)))[0]);

        async Task<string[]> SubjectsAsync(MessageFilter? filter, MessageSort? sort = null) =>
            [.. (await QueryAsync(browser, new(new([inbox.Id]), filter, sort))).Items.Select(row => row.Message.Subject!)];
    }

    [Fact]
    public async Task Actions_change_the_mail_server_first_and_keep_the_ids()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("one"), MailServer.Letter("two"), MailServer.Letter("three"));
        using var browser = user.OpenBrowser(server);
        var inbox = await FolderAsync(browser, "inbox");
        var ids = (await QueryAsync(browser, new(new([inbox.Id])))).Items.ToDictionary(row => row.Message.Subject!, row => row.RowId);

        var archived = await ApplyAsync(browser, new([ids["one"]], SourceFolderId: inbox.Id), new("archive"));
        var archive = await FolderAsync(browser, "archive");
        Assert.Equal([new(ids["one"], archive.Id, inbox.Id)], archived.Results);
        Assert.Equal(ids["one"], Assert.Single((await QueryAsync(browser, new(new([archive.Id])))).Items).RowId);
        await user.SynchronizeAsync(server);
        Assert.Equal(ids["one"], Assert.Single((await QueryAsync(browser, new(new([archive.Id])))).Items).RowId);

        // Once more after a lost answer: the message is not in the inbox any more, so nothing happens to it.
        Assert.Empty((await ApplyAsync(browser, new([ids["one"]], SourceFolderId: inbox.Id), new("delete"))).Results);

        await ApplyAsync(browser, new([ids["two"]], SourceFolderId: inbox.Id), new("delete"));
        var trash = await FolderAsync(browser, "trash");
        Assert.Equal((1, 1), (trash.Total, (await FolderAsync(browser, "inbox")).Total));
        Assert.Null(Assert.Single((await ApplyAsync(browser, new([ids["two"]], SourceFolderId: trash.Id), new("delete"))).Results).FolderId);
        await ApplyAsync(browser, new([ids["three"]], SourceFolderId: inbox.Id), new("markJunk"));
        var junk = await FolderAsync(browser, "junk");
        await ApplyAsync(browser, new([ids["three"]], SourceFolderId: junk.Id), new("markNotJunk"));
        await ApplyAsync(browser, new([ids["three"]]), new("copy", FolderId: archive.Id));

        using var client = await MailServer.Current.OpenAsync(user.Address);
        foreach (var (name, expected) in new[] { ("INBOX", new[] { "three" }), ("Archive", ["one", "three"]), ("Trash", []), ("Junk", []) })
        {
            var folder = await client.GetFolderAsync(name, _token);
            await folder.OpenAsync(FolderAccess.ReadOnly, _token);
            var subjects = folder.Count == 0 ? [] : (await folder.FetchAsync(0, -1, new FetchRequest(MessageSummaryItems.Envelope), _token)).Select(item => item.Envelope!.Subject!).Order().ToArray();
            Assert.Equal((name, string.Join(',', expected)), (name, string.Join(',', subjects)));
        }
    }

    [Fact]
    public async Task A_conversation_moves_only_where_the_person_was_looking()
    {
        var question = MailServer.Letter("Trip");
        var answer = MailServer.Letter("Re: Trip");
        answer.InReplyTo = question.MessageId;
        var user = await TestUser.SignInAsync(server, question);
        await user.DeliverAsync(server, "Sent", answer);
        using var browser = user.OpenBrowser(server);
        var inbox = await FolderAsync(browser, "inbox");
        var row = Assert.Single((await QueryAsync(browser, new(new([inbox.Id]), CollapseThreads: true))).Items);
        var result = await ApplyAsync(browser, new(ThreadIds: [row.RowId], SourceFolderId: inbox.Id), new("archive"));
        Assert.Equal(row.Message.Id, Assert.Single(result.Results).Id);
        Assert.Equal(1, (await FolderAsync(browser, "sent")).Total);
    }

    [Fact]
    public async Task Folders_keep_the_order_by_hand()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var inbox = await FolderAsync(browser, "inbox");
        Guid[] ids = [await CreateAsync("Ants", null), await CreateAsync("Bees", null), await CreateAsync("Cats", null)];
        var below = await CreateAsync("Below", ids[0]);
        Assert.Equal(["Ants", "Bees", "Cats"], await NamesAsync());

        // Unknown folders and those with a role are passed over. One request without any other is refused.
        await ArrangeAsync(HttpStatusCode.NoContent, false, ids[2], Guid.CreateVersion7(), inbox.Id, ids[0], ids[1]);
        await ArrangeAsync(HttpStatusCode.NotFound, false, Guid.CreateVersion7(), inbox.Id);
        await ArrangeAsync(HttpStatusCode.BadRequest, false);
        Assert.Equal(["Cats", "Ants", "Bees"], await NamesAsync());
        Assert.Equal("inbox", (await FoldersAsync(browser))[0].Role);

        // Reading the folders again changes nothing, and a new folder comes after those with a place.
        await CreateAsync("Aardvarks", null);
        await user.SynchronizeAsync(server);
        Assert.Equal(["Cats", "Ants", "Bees", "Aardvarks"], await NamesAsync());

        // Another name is no other place, but another parent is.
        await ChangeAsync(ids[2], new(Name: "Zebras"));
        Assert.Equal(["Zebras", "Ants", "Bees", "Aardvarks"], await NamesAsync());
        await ChangeAsync(ids[2], new(ParentId: ids[0]));
        Assert.Equal([below, ids[2]], (await FoldersAsync(browser)).Where(folder => folder.ParentId == ids[0]).Select(folder => folder.Id));
        await ChangeAsync(ids[2], new(ToTopLevel: true));
        Assert.Equal(["Ants", "Bees", "Aardvarks", "Zebras"], await NamesAsync());

        await ArrangeAsync(HttpStatusCode.NoContent, true, ids);
        Assert.Equal(["Aardvarks", "Ants", "Bees", "Zebras"], await NamesAsync());
        Assert.DoesNotContain(await FoldersAsync(browser), folder => folder.IsPlaced);

        async Task<string[]> NamesAsync() => [.. (await FoldersAsync(browser)).Where(folder => folder is { Role: null, ParentId: null }).Select(folder => folder.Name)];

        async Task<Guid> CreateAsync(string name, Guid? parent)
        {
            using var response = await browser.PostAsJsonAsync("api/v1/folders", new(inbox.AccountId, parent, name), Contract.FolderCreateRequest, _token);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync(Contract.FolderSummary, _token))!.Id;
        }

        async Task ChangeAsync(Guid id, FolderChangeRequest change)
        {
            using var response = await browser.PatchAsJsonAsync($"api/v1/folders/{id}", change, Contract.FolderChangeRequest, _token);
            response.EnsureSuccessStatusCode();
        }

        async Task ArrangeAsync(HttpStatusCode expected, bool isByName, params Guid[] order)
        {
            using var response = await browser.PostAsJsonAsync("api/v1/folders/actions/arrange", new(order, isByName), Contract.FolderArrangeRequest, _token);
            Assert.Equal(expected, response.StatusCode);
        }
    }

    [Fact]
    public async Task Folders_are_made_moved_emptied_and_thrown_away()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("one"), MailServer.Letter("two"));
        using var browser = user.OpenBrowser(server);
        var inbox = await FolderAsync(browser, "inbox");
        var projects = await CreateAsync("Projects", null);
        var child = await CreateAsync("Größe", projects.Id);
        Assert.Equal(projects.Id, child.ParentId);
        Guid[] ids = [.. (await QueryAsync(browser, new(new([inbox.Id])))).Items.Select(row => row.RowId)];

        // Nobody has looked into the new folder yet. The messages keep their ids all the same, so the move can be taken back.
        var moved = await ApplyAsync(browser, new(ids, SourceFolderId: inbox.Id), new("move", FolderId: child.Id));
        Assert.Equal(ids.Order(), moved.Results.Select(result => result.Id).Order());
        Assert.All(moved.Results, result => Assert.Equal(child.Id, result.FolderId));
        Assert.Equal(ids.Order(), (await QueryAsync(browser, new(new([child.Id])))).Items.Select(row => row.RowId).Order());

        // Renaming the parent keeps ids and messages of everything below.
        using var renamed = await browser.PatchAsJsonAsync($"api/v1/folders/{projects.Id}", new(Name: "Work"), Contract.FolderChangeRequest, _token);
        renamed.EnsureSuccessStatusCode();
        await user.SynchronizeAsync(server);
        var folders = await FoldersAsync(browser);
        Assert.Equal(("Work", projects.Id, 2), (folders.Single(folder => folder.Id == projects.Id).Name, folders.Single(folder => folder.Id == child.Id).ParentId, folders.Single(folder => folder.Id == child.Id).Total));

        using var read = await browser.PostAsync($"api/v1/folders/{child.Id}/actions/mark-all-read", null, _token);
        Assert.Equal(2, (await read.Content.ReadFromJsonAsync(Contract.FolderActionResponse, _token))!.Done);
        Assert.Equal(0, (await FoldersAsync(browser)).Single(folder => folder.Id == child.Id).Unread);
        using var nothing = await browser.PostAsync($"api/v1/folders/{child.Id}/actions/mark-all-read", null, _token);
        Assert.Equal(new(0), await nothing.Content.ReadFromJsonAsync(Contract.FolderActionResponse, _token));
        using var emptied = await browser.PostAsync($"api/v1/folders/{child.Id}/actions/empty", null, _token);
        emptied.EnsureSuccessStatusCode();
        await user.SynchronizeAsync(server);
        Assert.Equal((0, 2), ((await FoldersAsync(browser)).Single(folder => folder.Id == child.Id).Total, (await FolderAsync(browser, "trash")).Total));

        using var refused = await browser.DeleteAsync($"api/v1/folders/{inbox.Id}", _token);
        await refused.AssertProblemAsync(422, ProblemCodes.ProviderRefused);
        using var deleted = await browser.DeleteAsync($"api/v1/folders/{projects.Id}", _token);
        deleted.EnsureSuccessStatusCode();
        folders = await FoldersAsync(browser);
        Assert.Equal(folders.Single(folder => folder.Role == "trash").Id, folders.Single(folder => folder.Id == projects.Id).ParentId);

        // The same request once more: the folder is not where the person saw it, so it stays. Deleting it in the trash is another wish.
        using var again = await browser.DeleteAsync($"api/v1/folders/{projects.Id}", _token);
        Assert.Contains(await FoldersAsync(browser), folder => folder.Id == projects.Id);
        using var forGood = await browser.DeleteAsync($"api/v1/folders/{projects.Id}?parentId={folders.Single(folder => folder.Role == "trash").Id}", _token);
        Assert.DoesNotContain(await FoldersAsync(browser), folder => folder.Id == projects.Id || folder.Id == child.Id);

        async Task<FolderSummary> CreateAsync(string name, Guid? parent)
        {
            using var response = await browser.PostAsJsonAsync("api/v1/folders", new(inbox.AccountId, parent, name), Contract.FolderCreateRequest, _token);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync(Contract.FolderSummary, _token))!;
        }
    }

    [Fact]
    public async Task Marking_a_folder_as_read_is_undone_for_exactly_what_was_unread_before()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("One"), MailServer.Letter("Two"), MailServer.Letter("Three"));
        using var browser = user.OpenBrowser(server);
        var inbox = await FolderAsync(browser, "inbox");
        await ApplyAsync(browser, new([await FindAsync("Two")]), new("setRead", true));
        using var marked = await browser.PostAsync($"api/v1/folders/{inbox.Id}/actions/mark-all-read", null, _token);
        var answer = (await marked.Content.ReadFromJsonAsync(Contract.FolderActionResponse, _token))!;
        Assert.Equal((2, 0), (answer.Done, (await FolderAsync(browser, "inbox")).Unread));

        // What comes meanwhile and is read stays read.
        await user.DeliverAsync(server, "INBOX", MailServer.Letter("Four"));
        await ApplyAsync(browser, new([await FindAsync("Four")]), new("setRead", true));

        // The name of it is worth nothing to anybody else, nor for another folder.
        var undo = $"actions/undo-mark-all-read?undoId={answer.UndoId}";
        var other = await TestUser.SignInAsync(server);
        using var stranger = other.OpenBrowser(server);
        foreach (var (who, folder) in new[] { (stranger, inbox.Id), (stranger, (await FolderAsync(stranger, "inbox")).Id), (browser, (await FolderAsync(browser, "trash")).Id) })
        {
            using var refused = await who.PostAsync($"api/v1/folders/{folder}/{undo}", null, _token);
            await refused.AssertProblemAsync(404, ProblemCodes.NotFound);
        }

        // Twice, as after a lost answer.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var undone = await browser.PostAsync($"api/v1/folders/{inbox.Id}/{undo}", null, _token);
            Assert.Equal(new(2), await undone.Content.ReadFromJsonAsync(Contract.FolderActionResponse, _token));
            Assert.Equal(["One", "Three"], (await QueryAsync(browser, new(new([inbox.Id])))).Items.Where(row => row.Message.IsUnread).Select(row => row.Message.Subject).Order());
        }

        await user.SynchronizeAsync(server);
        Assert.Equal(2, (await FolderAsync(browser, "inbox")).Unread);

        async Task<Guid> FindAsync(string subject) => (await QueryAsync(browser, new(new([inbox.Id])))).Items.Single(row => row.Message.Subject == subject).Message.Id;
    }

    [Fact]
    public async Task Somebody_sees_how_full_the_mailbox_is_and_what_fills_it()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("small"));
        await user.DeliverAsync(server, "Archive", MailServer.Letter("large", new string('x', 200_000)), MailServer.Letter("large too", new string('y', 200_000)));
        using var browser = user.OpenBrowser(server);
        var storage = (await browser.GetFromJsonAsync($"api/v1/accounts/{user.Account.AccountId.Value}/storage", Contract.MailboxStorage, _token))!;
        Assert.Equal(1L << 30, storage.LimitBytes);
        Assert.InRange(storage.UsedBytes!.Value, 400_000, 1_000_000);
        var folders = await FoldersAsync(browser);
        Assert.Equal([("archive", 2), ("inbox", 1)], storage.Folders.Select(size => (folders.Single(folder => folder.Id == size.FolderId).Role, size.Messages)));
        Assert.InRange(storage.Folders[0].Bytes, 400_000, 420_000);
        using var foreign = await browser.GetAsync($"api/v1/accounts/{Guid.CreateVersion7()}/storage", _token);
        await foreign.AssertProblemAsync(404, ProblemCodes.NotFound);
    }

    [Fact]
    public async Task A_store_that_lost_something_is_repaired()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("one"), MailServer.Letter("two"), MailServer.Letter("three"));
        await server.Services.InScopeAsync(user.Scope, async services =>
        {
            var database = services.GetRequiredService<CowlookDbContext>();
            // The deletion last, because it is what the engine notices, and it may look at any moment.
            await database.Messages.Where(row => row.AccountId == user.Account.AccountId.Value && row.Subject == "one").ExecuteUpdateAsync(set => set.SetProperty(row => row.IsSeen, true), _token);
            await database.Messages.Where(row => row.AccountId == user.Account.AccountId.Value && row.Subject == "two").ExecuteDeleteAsync(_token);
        });
        await user.DeliverAsync(server, "INBOX", MailServer.Letter("four"));
        using var browser = user.OpenBrowser(server);
        var window = await QueryAsync(browser, new(new([(await FolderAsync(browser, "inbox")).Id])));
        Assert.Equal(["four", "one", "three", "two"], window.Items.Select(row => row.Message.Subject).Order());
        Assert.All(window.Items, row => Assert.True(row.Message.IsUnread));
    }

    [Fact]
    public async Task Marks_of_other_programs_arrive_and_deleted_messages_disappear_from_lists()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("one"), MailServer.Letter("two"));
        using (var client = await MailServer.Current.OpenAsync(user.Address))
        {
            await client.Inbox!.OpenAsync(FolderAccess.ReadWrite, _token);
            await client.Inbox.StoreAsync(0, new StoreFlagsRequest(StoreAction.Add, MessageFlags.Seen | MessageFlags.Flagged, ["$label1"]), _token);
            await client.Inbox.StoreAsync(1, new StoreFlagsRequest(StoreAction.Add, MessageFlags.Deleted), _token);
        }

        await user.SynchronizeAsync(server);
        using var browser = user.OpenBrowser(server);
        var inbox = await FolderAsync(browser, "inbox");
        var row = Assert.Single((await QueryAsync(browser, new(new([inbox.Id])))).Items);
        Assert.Equal(("one", false, true, "$label1"), (row.Message.Subject, row.Message.IsUnread, row.Message.IsFlagged, Assert.Single(row.Message.Categories)));
        var detail = await browser.GetFromJsonAsync($"api/v1/messages/{row.Message.Id}", Contract.MessageDetail, _token);
        Assert.Equal("me@example.test", Assert.Single(detail!.To).Address);
    }

    [Fact]
    public async Task Days_are_those_of_the_person_and_not_of_the_server()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("one"));
        using var browser = user.OpenBrowser(server);
        var inbox = await FolderAsync(browser, "inbox");
        var received = (await QueryAsync(browser, new(new([inbox.Id])))).Items[0].Message.ReceivedAt.ToOffset(TimeSpan.FromHours(5.5));
        Assert.Single((await QueryAsync(browser, new(new([inbox.Id]), new(After: received.AddMinutes(-1), Before: received.AddMinutes(1))))).Items);
        Assert.Empty((await QueryAsync(browser, new(new([inbox.Id]), new(After: received.AddMinutes(1))))).Items);
    }

    [Fact]
    public async Task An_action_reaches_everything_a_list_shows_but_nothing_else()
    {
        var user = await TestUser.SignInAsync(server, [.. Enumerable.Range(0, 230).Select(index => MailServer.Letter(index % 2 == 0 ? $"even {index}" : $"odd {index}"))]);
        using var browser = user.OpenBrowser(server);
        var inbox = await FolderAsync(browser, "inbox");
        var first = (await QueryAsync(browser, new(new([inbox.Id]), new(Subject: "even"), Limit: 1))).Items[0];
        var even = new MessageListTarget(new([inbox.Id]), new(Subject: "even"), Except: [first.RowId]);
        var done = await ApplyAsync(browser, new(List: even), new("setRead", true));
        Assert.Equal((114, 0, 0), (done.Done, done.Results.Count, done.Remaining));
        Assert.Equal(116, (await FolderAsync(browser, "inbox")).Unread);

        // The same again changes nothing, as after a lost answer.
        Assert.Equal(114, (await ApplyAsync(browser, new(List: even), new("setRead", true))).Done);

        // Mail that came after the list was looked at is not in it.
        Assert.Equal(0, (await ApplyAsync(browser, new(List: even with { Filter = new(Subject: "even", Before: DateTimeOffset.UnixEpoch) }), new("delete"))).Done);
        Assert.Equal(115, (await ApplyAsync(browser, new(List: even with { Except = null, CollapseThreads = true }), new("archive"))).Done);
        Assert.Equal((115, 115), ((await FolderAsync(browser, "inbox")).Total, (await FolderAsync(browser, "archive")).Total));
        Assert.All((await QueryAsync(browser, new(new([inbox.Id]), Limit: 200))).Items, row => Assert.StartsWith("odd", row.Message.Subject, StringComparison.Ordinal));
        using var refused = await browser.PostAsJsonAsync("api/v1/messages/batch", new(new(List: new(new([inbox.Id]))), new("copy", FolderId: inbox.Id)), Contract.MessageBatchRequest, _token);
        await refused.AssertProblemAsync(400, ProblemCodes.BadRequest);
    }

    private async Task<IReadOnlyList<FolderSummary>> FoldersAsync(HttpClient browser) =>
        (await browser.GetFromJsonAsync("api/v1/folders", Contract.FolderListResponse, _token))!.Items;

    private async Task<FolderSummary> FolderAsync(HttpClient browser, string role) => (await FoldersAsync(browser)).Single(folder => folder.Role == role);

    private async Task<MessageWindow> QueryAsync(HttpClient browser, MessageQuery query)
    {
        using var response = await browser.PostAsJsonAsync("api/v1/messages/query", query, Contract.MessageQuery, _token);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync(Contract.MessageWindow, _token))!;
    }

    private async Task<MessageBatchResponse> ApplyAsync(HttpClient browser, MessageTarget target, MessageAction action)
    {
        using var response = await browser.PostAsJsonAsync("api/v1/messages/batch", new(target, action), Contract.MessageBatchRequest, _token);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
        return (await response.Content.ReadFromJsonAsync(Contract.MessageBatchResponse, _token))!;
    }
}
