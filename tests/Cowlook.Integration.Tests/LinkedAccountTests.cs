using System.Net.Http.Json;
using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence;
using Cowlook.Server.Services;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Sync;
using MailKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>Mailboxes of another server beside the own one (WP-504). The other one tells less about its folders than Dovecot does.</summary>
public sealed class LinkedAccountTests(CowlookServer server)
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly string _other = $"{Guid.NewGuid():N}@example.test";

    [Fact]
    public async Task An_added_mailbox_stands_beside_the_own_one_and_sends_through_its_own_server()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        Assert.Contains(new LinkableServer("partner", "Partner Mail", HasRules: false, HasCalendars: true), ((await browser.GetFromJsonAsync("api/v1/back-ends", CowlookJsonContext.Default.LinkableServerList, _token))!.Items));
        await server.Mail.DeliverAsync(_other, "INBOX", MailServer.Letter("From the other side"));

        var request = new AccountLinkRequest(Guid.CreateVersion7(), "partner", _other, MailServer.Password);
        var listed = await LinkAsync(browser, request);
        Assert.Equal([(user.Address, true, "signIn", true, true), (_other, false, "linked", false, true)],
            listed.Select(account => (account.Address, account.IsPrimary, account.Origin, account.Capabilities.Rules, account.Capabilities.Calendar)));
        Assert.Equal((request.Id, "Partner Mail", new AccountLinks()), (listed[1].Id, listed[1].ServerName, listed[1].Links));

        // The same request again, as after a lost answer, and the same mailbox once more.
        Assert.Equal(2, (await LinkAsync(browser, request)).Count);
        await RefuseAsync(browser, request with { Id = Guid.CreateVersion7() }, ProblemCodes.AlreadyExists);

        var inbox = await FindFolderAsync(browser, request.Id, "inbox");
        await EventuallyAsync(async () => await ListSubjectsAsync(browser, inbox) is ["From the other side"]);
        Assert.Empty(await ListSubjectsAsync(browser, await FindFolderAsync(browser, user.Account.AccountId.Value, "inbox")));

        var senders = (await browser.GetFromJsonAsync("api/v1/senders", CowlookJsonContext.Default.SenderOptions, _token))!;
        Assert.Contains(senders.Identities, identity => identity.AccountId == request.Id && identity.Address == _other);
        var draft = await ReadAsync(browser.PostAsJsonAsync("api/v1/drafts", new("new", AccountId: request.Id), CowlookJsonContext.Default.DraftSeed, _token), CowlookJsonContext.Default.Draft);
        Assert.Equal((request.Id, _other), (draft.AccountId, draft.From.Address));
        draft = await ReadAsync(browser.PutAsJsonAsync($"api/v1/drafts/{draft.Id}", new(draft.From, [new(null, "ann@example.org")], [], [], "Over there", "<p>Hello</p>"), CowlookJsonContext.Default.DraftContent, _token), CowlookJsonContext.Default.Draft);
        await ReadAsync(browser.PostAsJsonAsync($"api/v1/drafts/{draft.Id}/actions/send", new(draft.Etag, 0), CowlookJsonContext.Default.SendRequest, _token), CowlookJsonContext.Default.OutboxItem);
        await EventuallyAsync(() => Task.FromResult(server.PartnerSubmission.Received.Any(message => message.From == _other)));
        Assert.Equal(_other, server.PartnerSubmission.Received.Single(message => message.From == _other).UserName);
        Assert.DoesNotContain(server.Submission.Received, message => message.From == _other);
        await EventuallyAsync(async () => await server.Mail.CountAsync(_other, "Sent") == 1);
    }

    [Fact]
    public async Task What_happens_elsewhere_in_an_added_mailbox_is_found_although_its_server_does_not_tell()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var uids = await server.Mail.DeliverAsync(_other, "INBOX", MailServer.Letter("one"), MailServer.Letter("two"), MailServer.Letter("three"));
        var request = new AccountLinkRequest(Guid.CreateVersion7(), "partner", _other, MailServer.Password);
        await LinkAsync(browser, request);
        var inbox = await FindFolderAsync(browser, request.Id, "inbox");
        await EventuallyAsync(async () => (await ListSubjectsAsync(browser, inbox)).Count == 3);

        using (var other = await server.Mail.OpenAsync(_other))
        {
            await other.Inbox!.OpenAsync(FolderAccess.ReadWrite, _token);
            await other.Inbox.StoreAsync(new UniqueId(uids[0]), new StoreFlagsRequest(StoreAction.Add, MessageFlags.Seen), _token);
            await other.Inbox.StoreAsync(new UniqueId(uids[1]), new StoreFlagsRequest(StoreAction.Add, MessageFlags.Deleted), _token);
            await other.Inbox.ExpungeAsync([new(uids[1])], _token);
        }

        await SynchroniseAsync(browser, request.Id);
        await EventuallyAsync(async () => await ListAsync(browser, inbox) is [{ Message: { Subject: "three", IsUnread: true } }, { Message: { Subject: "one", IsUnread: false } }]);
    }

    [Fact]
    public async Task A_password_is_tried_before_it_is_stored_and_nobody_can_shut_out_the_others()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var request = new AccountLinkRequest(Guid.CreateVersion7(), "partner", _other, "wrong");
        await RefuseAsync(browser, request with { BackendId = "mailcow" }, ProblemCodes.NotFound);
        await RefuseAsync(browser, request with { Address = "no address" }, ProblemCodes.BadRequest);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await RefuseAsync(browser, request, ProblemCodes.CredentialsRefused);
        }

        await RefuseAsync(browser, request with { Password = MailServer.Password }, ProblemCodes.RateLimited);
        Assert.Single((await browser.GetFromJsonAsync("api/v1/accounts", CowlookJsonContext.Default.AccountListResponse, _token))!.Items);

        // Somebody else has lost nothing by that.
        var friend = await TestUser.SignInAsync(server);
        using var second = friend.OpenBrowser(server);
        Assert.Equal(2, (await LinkAsync(second, request with { Id = Guid.CreateVersion7(), Password = MailServer.Password })).Count);
        var stored = await server.Services.InScopeAsync(friend.Scope, services => services.GetRequiredService<CowlookDbContext>().AccountCredentials.AsNoTracking().SingleAsync(_token));
        Assert.DoesNotContain(MailServer.Password, Encoding.UTF8.GetString(stored.ProtectedSecret), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_that_has_no_time_says_nothing_about_the_password()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var request = new AccountLinkRequest(Guid.CreateVersion7(), "partner", _other, MailServer.Password);
        await LinkAsync(browser, request);
        var account = new AccountScope(user.Scope.PrincipalId, new(request.Id));
        var engine = server.Services.GetRequiredService<IMailboxEngine>();
        server.PartnerMail.Busy[_other] = true;
        await engine.DropAsync(account);
        engine.RequestSync(account);
        await EventuallyAsync(async () => (await FindAccountAsync(browser, request.Id)).Connection.State == "unavailable");

        server.PartnerMail.Busy.Clear();
        await EventuallyAsync(async () =>
        {
            engine.RequestSync(account);
            return (await FindAccountAsync(browser, request.Id)).Connection.State == "active";
        });
    }

    [Fact]
    public async Task A_refused_password_is_not_tried_again_until_the_person_enters_another_one()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var request = new AccountLinkRequest(Guid.CreateVersion7(), "partner", _other, MailServer.Password);
        await LinkAsync(browser, request);
        var account = new AccountScope(user.Scope.PrincipalId, new(request.Id));
        var engine = server.Services.GetRequiredService<IMailboxEngine>();

        // As if somebody had changed it at the mail server.
        await server.Services.InScopeAsync(user.Scope, async services =>
        {
            var credentials = services.GetRequiredService<IAccountCredentialRepository>();
            await credentials.DeleteAsync(account, _token);
            await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token);
            credentials.Add(new(account, "entered-old", services.GetRequiredService<AccountPasswordProtector>().Protect("old"), DateTimeOffset.UtcNow));
            await transaction.CommitAsync(_token);
        });
        await engine.DropAsync(account);
        engine.RequestSync(account);
        await EventuallyAsync(async () => (await FindAccountAsync(browser, request.Id)).Connection is { State: "attentionRequired", Reason: "credential-rejected", Action: "enterPassword" });
        Assert.Equal("active", (await FindAccountAsync(browser, user.Account.AccountId.Value)).Connection.State);

        using (var refused = await browser.PostAsJsonAsync($"api/v1/accounts/{request.Id}/actions/reauthenticate", new("wrong"), CowlookJsonContext.Default.AccountPasswordRequest, _token))
        {
            await refused.AssertProblemAsync(422, ProblemCodes.CredentialsRefused);
        }

        await ReadAsync(browser.PostAsJsonAsync($"api/v1/accounts/{request.Id}/actions/reauthenticate", new(MailServer.Password), CowlookJsonContext.Default.AccountPasswordRequest, _token), CowlookJsonContext.Default.AccountListResponse);
        await EventuallyAsync(async () => (await FindAccountAsync(browser, request.Id)) is { Connection.State: "active", Sync.State: "live" });

        // The own account has no password that could be entered here.
        using var own = await browser.PostAsJsonAsync($"api/v1/accounts/{user.Account.AccountId.Value}/actions/reauthenticate", new(MailServer.Password), CowlookJsonContext.Default.AccountPasswordRequest, _token);
        await own.AssertProblemAsync(404, ProblemCodes.NotFound);
    }

    [Fact]
    public async Task A_removed_mailbox_leaves_nothing_here_and_everything_there()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("Own"));
        using var browser = user.OpenBrowser(server);
        await server.Mail.DeliverAsync(_other, "INBOX", MailServer.Letter("Stays"));
        var request = new AccountLinkRequest(Guid.CreateVersion7(), "partner", _other, MailServer.Password);
        await LinkAsync(browser, request);
        var inbox = await FindFolderAsync(browser, request.Id, "inbox");
        await EventuallyAsync(async () => (await ListSubjectsAsync(browser, inbox)).Count == 1);

        using (var own = await browser.DeleteAsync($"api/v1/accounts/{user.Account.AccountId.Value}", _token))
        {
            await own.AssertProblemAsync(422, ProblemCodes.PolicyViolation);
        }

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var response = await browser.DeleteAsync($"api/v1/accounts/{request.Id}", _token);
            response.EnsureSuccessStatusCode();
        }

        await server.Services.InScopeAsync(user.Scope, async services =>
        {
            var database = services.GetRequiredService<CowlookDbContext>();
            Assert.Equal((1, 0, 1), (await database.Accounts.CountAsync(_token), await database.AccountCredentials.CountAsync(_token), await database.Messages.CountAsync(_token)));
            Assert.Equal([AuditEvents.AccountLinked, AuditEvents.AccountUnlinked], await database.AuditEvents
                .Where(line => line.PrincipalId == user.Scope.PrincipalId.Value && line.Name.StartsWith("account.")).OrderBy(line => line.At).Select(line => line.Name).ToArrayAsync(_token));
        });
        Assert.Equal(1, await server.Mail.CountAsync(_other, "INBOX"));
    }

    [Fact]
    public async Task A_message_that_was_begun_in_one_account_leaves_from_the_other_with_everything_in_it()
    {
        var letter = MailServer.Letter("Plans");
        letter.Body = new Multipart("mixed") { new TextPart("plain") { Text = "See below" }, new MimePart("application", "octet-stream") { FileName = "plan.bin", Content = new MimeContent(new MemoryStream("the plan"u8.ToArray())) } };
        var user = await TestUser.SignInAsync(server, letter);
        using var browser = user.OpenBrowser(server);
        var request = new AccountLinkRequest(Guid.CreateVersion7(), "partner", _other, MailServer.Password);
        await LinkAsync(browser, request);
        var original = Assert.Single(await ListAsync(browser, await FindFolderAsync(browser, user.Account.AccountId.Value, "inbox"))).Message.Id;

        var draft = await ReadAsync(browser.PostAsJsonAsync("api/v1/drafts", new("forward", original), CowlookJsonContext.Default.DraftSeed, _token), CowlookJsonContext.Default.Draft);
        Assert.Equal(user.Account.AccountId.Value, draft.AccountId);
        using (var file = new ByteArrayContent("a note"u8.ToArray()))
        {
            await ReadAsync(browser.PostAsync($"api/v1/drafts/{draft.Id}/attachments?name=note.txt&inline=false", file, _token), CowlookJsonContext.Default.DraftAttachment);
        }

        var content = draft.ToContent() with { To = [new(null, "ann@example.org")], From = new(null, _other), AccountId = request.Id };
        var moved = await ReadAsync(browser.PutAsJsonAsync($"api/v1/drafts/{draft.Id}", content, CowlookJsonContext.Default.DraftContent, _token), CowlookJsonContext.Default.Draft);
        Assert.Equal((draft.Id, request.Id, _other), (moved.Id, moved.AccountId, moved.From.Address));
        Assert.Equal(["note.txt", "plan.bin"], moved.Attachments.Select(attachment => attachment.Name).Order());
        await server.Services.InScopeAsync(user.Scope, async services =>
        {
            var database = services.GetRequiredService<CowlookDbContext>();
            Assert.Equal(request.Id, (await database.Drafts.SingleAsync(_token)).AccountId);
            Assert.All(await database.DraftAttachments.ToArrayAsync(_token), attachment => Assert.Equal((request.Id, null), (attachment.AccountId, attachment.SourceId)));
        });

        await ReadAsync(browser.PostAsJsonAsync($"api/v1/drafts/{draft.Id}/actions/send", new(moved.Etag, 0), CowlookJsonContext.Default.SendRequest, _token), CowlookJsonContext.Default.OutboxItem);
        await EventuallyAsync(() => Task.FromResult(server.PartnerSubmission.Received.Any(message => message.From == _other)));
        var sent = server.PartnerSubmission.Received.Single(message => message.From == _other).Data;
        Assert.Contains(Convert.ToBase64String("the plan"u8), sent);
        Assert.Contains(Convert.ToBase64String("a note"u8), sent);

        // The original lies in the other mailbox and is marked there.
        await EventuallyAsync(async () => Assert.Single(await ListAsync(browser, await FindFolderAsync(browser, user.Account.AccountId.Value, "inbox"))).Message.IsForwarded);
        Assert.Equal(0, await server.Mail.CountAsync(user.Address, "Sent"));
    }

    [Fact]
    public async Task A_message_moves_into_another_mailbox_as_it_is_and_with_its_marks()
    {
        // Signed mail is worth nothing any more if a single byte changes on the way.
        var letter = MailServer.Letter("Moves", "Line one\r\n.\r\nGrüße  \r\n\r\nend");
        letter.Headers.Add("X-Odd", "  spaces   stay ");
        var user = await TestUser.SignInAsync(server, letter, MailServer.Letter("Stays"));
        using var browser = user.OpenBrowser(server);
        var request = new AccountLinkRequest(Guid.CreateVersion7(), "partner", _other, MailServer.Password);
        await LinkAsync(browser, request);
        var (own, other) = (await FindFolderAsync(browser, user.Account.AccountId.Value, "inbox"), await FindFolderAsync(browser, request.Id, "archive"));
        var before = (await ListAsync(browser, own)).Single(row => row.Message.Subject == "Moves").Message;
        foreach (var action in new MessageAction[] { new("setFlagged"), new("setPinned"), new("categorize", Category: "$label1"), new("setRead") })
        {
            await ApplyAsync(browser, new(MessageIds: [before.Id]), action);
        }

        var bytes = await browser.GetByteArrayAsync($"api/v1/messages/{before.Id}/raw", _token);
        var answer = await ApplyAsync(browser, new(MessageIds: [before.Id], SourceFolderId: own), new("move", FolderId: other));
        Assert.Equal((1, 0, null), (answer.Done, answer.Remaining, Assert.Single(answer.Results).FolderId));
        Assert.Equal(["Stays"], await ListSubjectsAsync(browser, own));
        await EventuallyAsync(async () => await ListAsync(browser, other) is [{ Message: { IsFlagged: true, IsPinned: true, IsUnread: false } }]);
        var after = Assert.Single(await ListAsync(browser, other)).Message;
        Assert.Equal((before.ReceivedAt, request.Id), (after.ReceivedAt, after.AccountId));
        Assert.Contains("$label1", after.Categories);
        Assert.Equal(bytes, await browser.GetByteArrayAsync($"api/v1/messages/{after.Id}/raw", _token));
        Assert.Equal((1, 1), (await server.Mail.CountAsync(user.Address, "INBOX"), await server.Mail.CountAsync(_other, "Archive")));

        // The same request again, as after a lost answer, and then back as a copy.
        await ApplyAsync(browser, new(MessageIds: [before.Id], SourceFolderId: own), new("move", FolderId: other));
        Assert.Equal(1, await server.Mail.CountAsync(_other, "Archive"));
        await ApplyAsync(browser, new(MessageIds: [after.Id]), new("copy", FolderId: own));
        Assert.Equal((2, 1), (await server.Mail.CountAsync(user.Address, "INBOX"), await server.Mail.CountAsync(_other, "Archive")));

        // Everything a list shows goes along too.
        await EventuallyAsync(async () => (await ListAsync(browser, own)).Count == 2);
        answer = await ApplyAsync(browser, new(List: new(new([own]))), new("move", FolderId: other));
        Assert.Equal((2, 0), (answer.Done, answer.Remaining));
        Assert.Equal((0, 3), (await server.Mail.CountAsync(user.Address, "INBOX"), await server.Mail.CountAsync(_other, "Archive")));
    }

    [Fact]
    public async Task A_message_that_does_not_arrive_in_the_other_mailbox_stays_where_it_is()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("Precious"));
        using var browser = user.OpenBrowser(server);
        var request = new AccountLinkRequest(Guid.CreateVersion7(), "partner", _other, MailServer.Password);
        await LinkAsync(browser, request);
        var own = await FindFolderAsync(browser, user.Account.AccountId.Value, "inbox");
        var message = Assert.Single(await ListAsync(browser, own)).Message.Id;
        var target = await ReadAsync(browser.PostAsJsonAsync("api/v1/folders", new(request.Id, null, "Shelf"), CowlookJsonContext.Default.FolderCreateRequest, _token), CowlookJsonContext.Default.FolderSummary);

        // Somebody deletes the folder with another program, and cowlook does not know yet.
        using (var other = await server.Mail.OpenAsync(_other))
        {
            await (await other.GetFolderAsync("Shelf", _token)).DeleteAsync(_token);
        }

        using (var response = await browser.PostAsJsonAsync("api/v1/messages/batch", new(new(MessageIds: [message], SourceFolderId: own), new("move", FolderId: target.Id)), CowlookJsonContext.Default.MessageBatchRequest, _token))
        {
            Assert.False(response.IsSuccessStatusCode);
        }

        Assert.Equal(1, await server.Mail.CountAsync(user.Address, "INBOX"));

        // A draft has its files and its sender here, so it changes the mailbox with the sender only.
        var drafts = await FindFolderAsync(browser, request.Id, "drafts");
        using var refused = await browser.PostAsJsonAsync("api/v1/messages/batch", new(new(MessageIds: [message], SourceFolderId: own), new("move", FolderId: drafts)), CowlookJsonContext.Default.MessageBatchRequest, _token);
        await refused.AssertProblemAsync(422, ProblemCodes.UnsupportedByAccount);
        Assert.Equal(1, await server.Mail.CountAsync(user.Address, "INBOX"));
    }

    [Fact]
    public async Task A_draft_has_one_copy_even_if_the_server_does_not_say_where_it_is()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var request = new AccountLinkRequest(Guid.CreateVersion7(), "partner", _other, MailServer.Password);
        await LinkAsync(browser, request);
        var draft = await ReadAsync(browser.PostAsJsonAsync("api/v1/drafts", new("new", AccountId: request.Id), CowlookJsonContext.Default.DraftSeed, _token), CowlookJsonContext.Default.Draft);
        foreach (var subject in new[] { "First", "Second", "Third" })
        {
            draft = await ReadAsync(browser.PutAsJsonAsync($"api/v1/drafts/{draft.Id}", draft.ToContent() with { Subject = subject }, CowlookJsonContext.Default.DraftContent, _token), CowlookJsonContext.Default.Draft);
            await server.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<IDraftService>().StoreCopyAsync(user.Scope, draft.Id, _token));
        }

        Assert.Equal(1, await server.Mail.CountAsync(_other, "Drafts"));
    }

    [Fact]
    public async Task What_the_other_server_does_not_have_is_said_and_not_tried()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var request = new AccountLinkRequest(Guid.CreateVersion7(), "plain", _other, MailServer.Password);
        await LinkAsync(browser, request);
        using (var rules = await browser.GetAsync($"api/v1/accounts/{request.Id}/rules", _token))
        {
            await rules.AssertProblemAsync(422, ProblemCodes.UnsupportedByAccount);
        }

        // Calendars and contacts are those of the own server.
        var calendars = (await browser.GetFromJsonAsync("api/v1/calendars", CowlookJsonContext.Default.CalendarListResponse, _token))!;
        Assert.Equal([user.Account.AccountId.Value], calendars.Accounts.Select(account => account.AccountId));

        // What somebody is invited to over there can be put into the own calendar, but nobody here can answer for that address.
        await server.Mail.DeliverAsync(_other, "INBOX", Invitations.Letter("REQUEST", _other, "over-there", "Elsewhere"));
        await user.SynchronizeCalendarsAsync(server);
        var inbox = await FindFolderAsync(browser, request.Id, "inbox");
        await SynchroniseAsync(browser, request.Id);
        await EventuallyAsync(async () => (await ListAsync(browser, inbox)).Count == 1);
        var message = Assert.Single(await ListAsync(browser, inbox)).Message.Id;
        var card = (await browser.GetFromJsonAsync($"api/v1/messages/{message}/invitation?zone=Europe/Berlin", CowlookJsonContext.Default.InvitationCard, _token))!;
        Assert.Equal(["add"], card.Actions);
    }

    [Fact]
    public async Task The_password_of_an_added_mailbox_without_calendars_reaches_no_calendar_server()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var request = new AccountLinkRequest(Guid.CreateVersion7(), "plain", _other, MailServer.Password);
        await LinkAsync(browser, request);
        Assert.False((await FindAccountAsync(browser, request.Id)).Capabilities.Calendar);
        var inbox = await FindFolderAsync(browser, request.Id, "inbox");
        foreach (var (method, path, body) in new (string, string, string?)[]
        {
            ("POST", "calendars", $$"""{"id":"{{Guid.CreateVersion7()}}","accountId":"{{request.Id}}","name":"New"}"""),
            ("POST", "address-books", $$"""{"id":"{{Guid.CreateVersion7()}}","accountId":"{{request.Id}}","name":"New"}"""),
            ("POST", "calendar-sources", $$"""{"id":"{{Guid.CreateVersion7()}}","accountId":"{{request.Id}}","kind":"server","address":"{{DavServer.Current.BaseUrl}}","userName":"{{DavServer.Stranger}}","password":"any"}"""),
            ("GET", $"shared-calendars?accountId={request.Id}&owner=ben@example.test", null),
            ("GET", $"shared-address-books?accountId={request.Id}&owner=ben@example.test", null),
            ("POST", "busy-times/query", $$"""{"accountId":"{{request.Id}}","people":["ben@example.test"],"from":"2026-12-28","to":"2026-12-30","zone":"Europe/Berlin"}"""),
            ("GET", $"folders/{inbox}/shares", null),
            ("PUT", $"folders/{inbox}/shares", """{"person":"ben@example.test","rights":["see","read"]}""")
        })
        {
            using var message = new HttpRequestMessage(new(method), $"api/v1/{path}") { Content = body is null ? null : HttpAssertions.Json(body) };
            using var response = await browser.SendAsync(message, _token);
            Assert.True((int)response.StatusCode is 404 or 422, $"{method} {path} gave {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(_token)}");
        }

        await user.SynchronizeCalendarsAsync(server);
        Assert.True(await DavServer.Current.HasSeenAsync(user.Address));
        Assert.False(await DavServer.Current.HasSeenAsync(_other));
        Assert.False(await server.PartnerCalendars.HasSeenAsync(_other));
    }

    private static async Task<T> ReadAsync<T>(Task<HttpResponseMessage> call, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type)
    {
        using var response = await call;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync(type, TestContext.Current.CancellationToken))!;
    }

    private static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        for (var attempt = 0; !await condition(); attempt++)
        {
            Assert.True(attempt < 150, "It has not happened in time.");
            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }

    private async Task<IReadOnlyList<AccountSummary>> LinkAsync(HttpClient browser, AccountLinkRequest request) =>
        (await ReadAsync(browser.PostAsJsonAsync("api/v1/accounts", request, CowlookJsonContext.Default.AccountLinkRequest, _token), CowlookJsonContext.Default.AccountListResponse)).Items;

    private async Task RefuseAsync(HttpClient browser, AccountLinkRequest request, string code)
    {
        using var response = await browser.PostAsJsonAsync("api/v1/accounts", request, CowlookJsonContext.Default.AccountLinkRequest, _token);
        await response.AssertProblemAsync((int)response.StatusCode, code);
    }

    private Task<MessageBatchResponse> ApplyAsync(HttpClient browser, MessageTarget target, MessageAction action) =>
        ReadAsync(browser.PostAsJsonAsync("api/v1/messages/batch", new(target, action), CowlookJsonContext.Default.MessageBatchRequest, _token), CowlookJsonContext.Default.MessageBatchResponse);

    private async Task<AccountSummary> FindAccountAsync(HttpClient browser, Guid id) =>
        (await browser.GetFromJsonAsync("api/v1/accounts", CowlookJsonContext.Default.AccountListResponse, _token))!.Items.Single(account => account.Id == id);

    private async Task SynchroniseAsync(HttpClient browser, Guid account) =>
        (await browser.PostAsync($"api/v1/accounts/{account}/actions/sync", null, _token)).Dispose();

    private async Task<Guid> FindFolderAsync(HttpClient browser, Guid account, string role)
    {
        FolderSummary? found = null;
        await EventuallyAsync(async () => (found = (await browser.GetFromJsonAsync("api/v1/folders", CowlookJsonContext.Default.FolderListResponse, _token))!.Items
            .FirstOrDefault(folder => folder.AccountId == account && folder.Role == role)) is not null);
        return found!.Id;
    }

    private async Task<IReadOnlyList<MessageRow>> ListAsync(HttpClient browser, Guid folder) =>
        (await ReadAsync(browser.PostAsJsonAsync("api/v1/messages/query", new(new([folder])), CowlookJsonContext.Default.MessageQuery, _token), CowlookJsonContext.Default.MessageWindow)).Items;

    private async Task<IReadOnlyList<string?>> ListSubjectsAsync(HttpClient browser, Guid folder) => [.. (await ListAsync(browser, folder)).Select(item => item.Message.Subject)];
}
