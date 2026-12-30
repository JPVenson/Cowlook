using System.Net.Http.Json;
using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Persistence;
using Cowlook.Server.Services;
using Cowlook.Server.Services.Mail;
using Cowlook.Server.Services.Operations;
using Cowlook.Server.Services.Sync;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using Xunit;
using static Cowlook.Integration.Tests.ComposeCalls;

namespace Cowlook.Integration.Tests;

/// <summary>What must not happen when several things come together: lost mail, mail sent twice, and one mailbox that holds up another.</summary>
public sealed class ReliabilityTests(CowlookServer server)
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_draft_of_another_program_stays_when_somebody_only_looks_at_it()
    {
        var (user, browser, draft) = await OpenForeignDraftAsync();
        using (browser)
        {
            (await browser.DeleteAsync($"api/v1/drafts/{draft.Id}", _token)).EnsureSuccessStatusCode();
            await user.SynchronizeAsync(server);
            Assert.Equal(1, await server.Mail.CountAsync(user.Address, "Drafts"));

            // Whoever changes it and then throws it away means it.
            draft = await CreateAsync(browser, new("open", (await FindFirstAsync(browser, "drafts")).Id));
            draft = await SaveAsync(browser, draft, ContentOf(draft) with { Subject = "Changed" });
            (await browser.DeleteAsync($"api/v1/drafts/{draft.Id}", _token)).EnsureSuccessStatusCode();
            await EventuallyAsync(async () => await server.Mail.CountAsync(user.Address, "Drafts") == 0);
        }
    }

    [Fact]
    public async Task A_draft_of_another_program_keeps_its_files_and_its_hidden_recipients()
    {
        var (user, browser, draft) = await OpenForeignDraftAsync();
        using (browser)
        {
            foreach (var subject in new[] { "First change", "Second change" })
            {
                draft = await SaveAsync(browser, draft, ContentOf(draft) with { Subject = subject, To = [new(null, "ann@example.org")], Bcc = [new(null, "hidden@example.org")] });
                (await browser.PostAsync($"api/v1/drafts/{draft.Id}/actions/store-copy", null, _token)).EnsureSuccessStatusCode();
                await user.SynchronizeAsync(server);
            }

            using (var other = await server.Mail.OpenAsync(user.Address))
            {
                var folder = await other.GetFolderAsync("Drafts", _token);
                await folder.OpenAsync(MailKit.FolderAccess.ReadOnly, _token);
                Assert.Equal(1, folder.Count);
                Assert.Equal("hidden@example.org", (await folder.GetMessageAsync(0, _token)).Bcc.Mailboxes.Single().Address);
            }

            await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Done);
            Assert.Contains("report.txt", Assert.Single(server.Submission.Received, message => message.UserName == user.Address).Data, StringComparison.Ordinal);
            await EventuallyAsync(async () => await server.Mail.CountAsync(user.Address, "Drafts") == 0);
        }
    }

    [Theory]
    [InlineData("Content-Type: text/calendar; method*=utf-8''REQUEST%00; charset=utf-8")]
    [InlineData("Content-Type: text/calendar; method=\"=?utf-8?Q?A=00B?=\"; charset=utf-8")]
    [InlineData("Content-Type: text/calendar; method*=utf-16''%00%D8; charset=utf-8")]
    public async Task One_crafted_letter_does_not_hide_those_after_it(string type)
    {
        var user = await TestUser.SignInAsync(server);
        using (var client = await server.Mail.OpenAsync(user.Address))
        {
            var raw = $"From: eve@example.org\r\nTo: me@example.test\r\nSubject: Crafted\r\nMessage-ID: <{Guid.NewGuid():N}@example.org>\r\nMIME-Version: 1.0\r\n{type}\r\n\r\nBEGIN:VCALENDAR\r\nEND:VCALENDAR\r\n";
            await client.Inbox!.AppendAsync(new MailKit.AppendRequest(await MimeMessage.LoadAsync(new MemoryStream(Encoding.Latin1.GetBytes(raw)), _token), MailKit.MessageFlags.None), _token);
        }

        await user.DeliverAsync(server, "INBOX", MailServer.Letter("After"));
        using var browser = user.OpenBrowser(server);
        Assert.Equal("Crafted, After", await ListSubjectsAsync(browser, "inbox"));
    }

    [Fact]
    public async Task A_message_that_is_sent_while_its_draft_is_copied_stays_locked_and_leaves_once()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        for (var round = 0; round < 4; round++)
        {
            var draft = await WriteAsync(browser, user.Address, $"round{round}@example.org");
            await UploadAsync(browser, draft.Id, "large.bin", "application/octet-stream", new byte[4 << 20]);
            var copy = browser.PostAsync($"api/v1/drafts/{draft.Id}/actions/store-copy", null, _token);
            await Task.Delay(20 + (40 * round), _token);
            var item = await SendAsync(browser, draft, undoSeconds: 2);
            (await copy).EnsureSuccessStatusCode();
            Assert.Equal(item.Id, (await GetAsync(browser, $"drafts/{draft.Id}", CowlookJsonContext.Default.Draft)).LockedBy);
            using (var change = await browser.PutAsJsonAsync($"api/v1/drafts/{draft.Id}", ContentOf(draft) with { Subject = "Too late" }, CowlookJsonContext.Default.DraftContent, _token))
            {
                await change.AssertProblemAsync(409, ProblemCodes.DraftLocked);
            }

            await WaitAsync(browser, item.Id, SendStates.Done);
        }

        Assert.Equal(["round0@example.org", "round1@example.org", "round2@example.org", "round3@example.org"],
            server.Submission.Received.Where(message => message.From == user.Address).Select(message => message.Recipients.Single()).Order(StringComparer.Ordinal));
        await EventuallyAsync(async () => await server.Mail.CountAsync(user.Address, "Drafts") == 0);
    }

    [Fact]
    public async Task Writing_on_while_a_draft_is_copied_leaves_one_copy()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var draft = await WriteAsync(browser, user.Address, "ann@example.org");
        await UploadAsync(browser, draft.Id, "large.bin", "application/octet-stream", new byte[4 << 20]);
        for (var round = 0; round < 3; round++)
        {
            var copy = browser.PostAsync($"api/v1/drafts/{draft.Id}/actions/store-copy", null, _token);
            await Task.Delay(40, _token);
            draft = await SaveAsync(browser, draft, ContentOf(draft) with { Subject = $"Version {round}" });
            (await copy).EnsureSuccessStatusCode();
        }

        (await browser.PostAsync($"api/v1/drafts/{draft.Id}/actions/store-copy", null, _token)).EnsureSuccessStatusCode();
        Assert.Equal(1, await server.Mail.CountAsync(user.Address, "Drafts"));
    }

    [Fact]
    public async Task Two_requests_at_the_same_moment_send_one_message()
    {
        await using var host = Hook(await server.CreateDatabaseAsync());
        var user = await TestUser.SignInAsync(host);
        using var browser = user.OpenBrowser(host);

        // The first attempt is put off, so a second operation would have time to go out as well.
        var transport = host.Services.GetRequiredService<HookedTransport>();
        transport.IsBusy = true;
        for (var round = 0; round < 5; round++)
        {
            var draft = await WriteAsync(browser, user.Address, $"twice{round}@example.org");
            var both = await Task.WhenAll(SendAsync(browser, draft), SendAsync(browser, draft));
            Assert.Equal(both[0].Id, both[1].Id);
            var save = browser.PutAsJsonAsync($"api/v1/drafts/{(draft = await WriteAsync(browser, user.Address, $"save{round}@example.org")).Id}",
                ContentOf(draft) with { Subject = "Changed" }, CowlookJsonContext.Default.DraftContent, _token);
            var send = browser.PostAsJsonAsync($"api/v1/drafts/{draft.Id}/actions/send", new(draft.Etag, 60), CowlookJsonContext.Default.SendRequest, _token);
            Assert.Single(await Task.WhenAll(save, send), response => response.IsSuccessStatusCode);
        }

        var items = (await GetAsync(browser, "outbox", CowlookJsonContext.Default.OutboxList)).Items;
        Assert.Equal(5, items.Count(item => item.Recipients[0].StartsWith("twice", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_message_comes_back_from_a_snooze_after_the_store_was_emptied()
    {
        var clock = new TestClock();
        await using var host = server.StartAnother(await server.CreateDatabaseAsync(), clock);
        var user = await TestUser.SignInAsync(host, MailServer.Letter("Later"));
        using var browser = user.OpenBrowser(host);
        var row = await FindFirstAsync(browser, "inbox");
        await SnoozeAsync(2);

        // Taken back and put off for longer: only the last time counts.
        await user.SynchronizeAsync(host);
        var waiting = (await GetAsync(browser, "folders", CowlookJsonContext.Default.FolderListResponse)).Items.Single(folder => folder.Role == FolderRoles.Snoozed);
        await ActAsync(row.Id, waiting.Id, new("move", FolderId: row.FolderId));
        await SnoozeAsync(3);
        await host.Services.GetRequiredService<AccountCleaner>().PurgeAsync(user.Account, AccountCleaner.Operator, _token);
        clock.Advance(TimeSpan.FromHours(2.5));
        await user.SynchronizeAsync(host);
        await host.Services.GetRequiredService<SnoozeWorker>().RunAsync(_token);
        Assert.Equal((1, 0), (await server.Mail.CountAsync(user.Address, "Snoozed"), await server.Mail.CountAsync(user.Address, "INBOX")));

        await host.Services.GetRequiredService<AccountCleaner>().PurgeAsync(user.Account, AccountCleaner.Operator, _token);
        clock.Advance(TimeSpan.FromHours(1));
        await host.Services.GetRequiredService<SnoozeWorker>().RunAsync(_token);
        await user.SynchronizeAsync(host);
        clock.Advance(TimeSpan.FromMinutes(1));
        await host.Services.GetRequiredService<SnoozeWorker>().RunAsync(_token);
        Assert.Equal((0, 1), (await server.Mail.CountAsync(user.Address, "Snoozed"), await server.Mail.CountAsync(user.Address, "INBOX")));

        Task SnoozeAsync(int hours) => ActAsync(row.Id, row.FolderId, new("snooze", Until: clock.GetUtcNow().AddHours(hours)));

        async Task ActAsync(Guid message, Guid folder, MessageAction action)
        {
            using var answer = await browser.PostAsJsonAsync("api/v1/messages/batch", new(new([message], SourceFolderId: folder), action), CowlookJsonContext.Default.MessageBatchRequest, _token);
            answer.EnsureSuccessStatusCode();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_forwarded_message_is_copied_although_its_original_has_to_be_fetched(bool isDiskLow)
    {
        await using var host = server.StartAnother(await server.CreateDatabaseAsync());
        var user = await TestUser.SignInAsync(host, WithFile("Report"));
        using var browser = user.OpenBrowser(host);
        if (isDiskLow)
        {
            ((FakeDisk)host.Services.GetRequiredService<IDiskSpace>()).FreeBytes = host.Services.GetRequiredService<StorageGuard>().MinFreeSpace * 3 / 4;
        }

        var draft = await CreateAsync(browser, new("forward", (await FindFirstAsync(browser, "inbox")).Id));
        draft = await SaveAsync(browser, draft, ContentOf(draft) with { To = [new(null, "ann@example.org")] });
        host.Services.GetRequiredService<MessageCache>().Forget(user.Account.AccountId);
        (await browser.PostAsync($"api/v1/drafts/{draft.Id}/actions/store-copy", null, _token).WaitAsync(TimeSpan.FromSeconds(20), _token)).EnsureSuccessStatusCode();
        Assert.Equal(1, await server.Mail.CountAsync(user.Address, "Drafts"));
    }

    [Fact]
    public async Task A_reply_to_a_message_nobody_may_mark_is_done_when_it_has_left()
    {
        var owner = await TestUser.SignInAsync(server);
        var user = await TestUser.SignInAsync(server);
        using (var client = await server.Mail.OpenAsync(owner.Address))
        {
            var team = (await client.GetFolder(client.PersonalNamespaces[0]).CreateAsync("Team", isMessageFolder: true, _token))!;
            await team.AddAccessRightsAsync(user.Address, new MailKit.AccessRights("lr"), _token);
        }

        await owner.DeliverAsync(server, "Team", MailServer.Letter("Shared letter"));
        server.Services.GetRequiredService<IMailboxEngine>().Drop(user.Account);
        await user.SynchronizeAsync(server);
        using var browser = user.OpenBrowser(server);
        var shared = (await GetAsync(browser, "folders", CowlookJsonContext.Default.FolderListResponse)).Items.First(folder => folder is { IsShared: true, Name: "Team" });
        MessageSummary? row = null;
        await EventuallyAsync(async () =>
        {
            using var response = await browser.PostAsJsonAsync("api/v1/messages/query", new MessageQuery(new([shared.Id])), CowlookJsonContext.Default.MessageQuery, _token);
            row = (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.MessageWindow, _token))!.Items is [var first, ..] ? first.Message : null;
            return row is not null;
        });
        var item = await SendAsync(browser, await CreateAsync(browser, new("reply", row!.Id)));
        Assert.Empty((await WaitAsync(browser, item.Id, SendStates.Done)).Warnings);
        Assert.Equal(1, await server.Mail.CountAsync(user.Address, "Sent"));
    }

    [Fact]
    public async Task What_was_running_when_the_database_stopped_goes_on()
    {
        await using var host = server.StartAnother(await server.CreateDatabaseAsync());
        var user = await TestUser.SignInAsync(host);
        using var browser = user.OpenBrowser(host);
        var item = await SendAsync(browser, await WriteAsync(browser, user.Address, "ann@example.org"), undoSeconds: 60);

        // As it stands in the store after the message was accepted and nothing could be written any more.
        await host.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<CowlookDbContext>().Database.ExecuteSqlAsync(
            $"UPDATE core.send_operation SET state = 'running', stage = 'building', next_attempt_at = NULL WHERE account_id = {user.Account.AccountId.Value} AND id = {item.Id}", _token));
        await WaitAsync(browser, item.Id, SendStates.Done);
        Assert.Single(server.Submission.Received, message => message.From == user.Address);
    }

    [Fact]
    public async Task Everybody_has_one_connection_for_work_however_many_ask_at_once()
    {
        await using var host = Hook(await server.CreateDatabaseAsync());
        var stores = host.Services.GetRequiredService<CountingStores>();
        var engine = host.Services.GetRequiredService<IMailboxEngine>();
        for (var round = 0; round < 12; round++)
        {
            var user = await TestUser.SignInAsync(host);
            await engine.DropAsync(user.Account);
            var before = stores.Created.Count;
            await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => engine.RequestSync(user.Account))));
            await EventuallyAsync(() => Task.FromResult(stores.Created.Count > before));
            await Task.Delay(150, _token);

            // One works and one waits for news.
            Assert.InRange(stores.Created.Count - before, 1, 2);
            await engine.DropAsync(user.Account);
        }

        Assert.DoesNotContain(stores.Created, store => store.IsConnected);
    }

    [Fact]
    public async Task More_people_than_connections_can_all_read_their_mail()
    {
        const int Limit = 3;
        await using var host = Hook(await server.CreateDatabaseAsync(), ("Cowlook:BackEnds:mailcow:Imap:MaxConnections", $"{Limit}"));
        var (stores, budget) = (host.Services.GetRequiredService<CountingStores>(), host.Services.GetRequiredService<ConnectionBudget>());
        Assert.Equal(Limit, budget.Limit);
        var users = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => PatientlyAsync(() => TestUser.SignInAsync(host))));
        var most = 0;
        using var watching = CancellationTokenSource.CreateLinkedTokenSource(_token);
        var watch = Task.Run(async () =>
        {
            while (!watching.IsCancellationRequested)
            {
                most = Math.Max(most, stores.Created.Count(store => store.IsConnected));
                await Task.Delay(5, CancellationToken.None);
            }
        }, _token);
        for (var round = 0; round < 3; round++)
        {
            await Task.WhenAll(users.Select(async user =>
            {
                await server.Mail.DeliverAsync(user.Address, "INBOX", WithFile($"Round {round}"));
                await PatientlyAsync(async () =>
                {
                    await user.SynchronizeAsync(host);
                    return true;
                });
            }));
        }

        await watching.CancelAsync();
        await watch;
        Assert.InRange(most, 1, Limit);
        Assert.NotNull(budget.LastWait);
        foreach (var user in users)
        {
            using var browser = user.OpenBrowser(host);
            Assert.Equal("Round 2", (await FindFirstAsync(browser, "inbox")).Subject);
        }
    }

    [Fact]
    public async Task Work_for_an_account_that_was_just_closed_is_answered_at_once()
    {
        var user = await TestUser.SignInAsync(server);
        var actor = ActivatorUtilities.CreateInstance<AccountActor>(server.Services, user.Account);
        Assert.True(await actor.RunAsync(JobPriority.Interactive, (_, _) => Task.FromResult(true), _token));
        await actor.DisposeAsync();
        await Assert.ThrowsAsync<BackEndUnavailableException>(() =>
            actor.RunAsync(JobPriority.Interactive, (_, _) => Task.FromResult(true), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5), _token));
    }

    [Fact]
    public async Task A_folder_that_cannot_be_opened_is_not_asked_for_all_the_time()
    {
        await using var host = Hook(await server.CreateDatabaseAsync());
        var user = await TestUser.SignInAsync(host);
        await server.Mail.DeliverAsync(user.Address, "Archive", MailServer.Letter("Damaged"));
        await server.Mail.ExecuteAsync($"cd /var/mail/{user.Address} && d=$(find . -type d -name '*Archive*' | head -1) && chown -R 0:0 $d && chmod -R go-rwx $d && chmod 755 $d");
        var stores = host.Services.GetRequiredService<CountingStores>();
        var before = stores.CountCalls("ListFoldersAsync");
        host.Services.GetRequiredService<IMailboxEngine>().RequestSync(user.Account);
        await Task.Delay(3000, _token);
        Assert.InRange(stores.CountCalls("ListFoldersAsync") - before, 1, 5);
    }

    [Fact]
    public async Task Everything_but_the_message_the_mail_server_cannot_read_is_there()
    {
        await using var host = server.StartAnother(await server.CreateDatabaseAsync());
        var user = await TestUser.SignInAsync(host);
        var engine = host.Services.GetRequiredService<IMailboxEngine>();

        // As one piece of work of the account. Otherwise it could read the message before it is damaged, and have 120 for good.
        await engine.RunAsync(user.Account, JobPriority.Interactive, async (_, _) =>
        {
            await server.Mail.DeliverAsync(user.Address, "Archive", [.. Enumerable.Range(0, 120).Select(number => MailServer.Letter($"Old {number}"))]);
            await server.Mail.ExecuteAsync($"cd /var/mail/{user.Address} && f=$(find . -path '*Archive*' -type f \\( -path '*/cur/*' -o -path '*/new/*' \\) | sort | sed -n 30p) && chmod 000 \"$f\" && find . -name dovecot.index.cache -delete");
            return true;
        }, _token);

        // The mail server drops the connection each time. Alone this takes ten seconds, beside all other tests much longer.
        var count = 0;
        await EventuallyAsync(async () =>
        {
            engine.RequestSync(user.Account);
            count = await host.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<CowlookDbContext>().Messages.CountAsync(_token));
            return count == 119;
        }, seconds: 90, () => $"There are {count} messages.");
    }

    [Fact]
    public async Task One_draft_that_cannot_be_copied_does_not_keep_the_others_from_theirs()
    {
        var clock = new TestClock();
        await using var host = server.StartAnother(await server.CreateDatabaseAsync(), clock);
        var user = await TestUser.SignInAsync(host);
        using var browser = user.OpenBrowser(host);
        var broken = await WriteAsync(browser, user.Address, "ann@example.org");
        var file = await UploadAsync(browser, broken.Id, "gone.txt", "text/plain", "gone"u8.ToArray());
        File.Delete(host.Services.GetRequiredService<Server.Services.Compose.ComposeFiles>().PathOfAttachment(user.Account.AccountId, file.Id));
        await WriteAsync(browser, user.Address, "ben@example.org");
        clock.Advance(TimeSpan.FromSeconds(40));
        await EventuallyAsync(async () => await server.Mail.CountAsync(user.Address, "Drafts") == 1, seconds: 45);
    }

    [Fact]
    public async Task A_message_goes_to_the_others_when_one_recipient_does_not_exist()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        using var tab = new ClientTests.Tab(user.OpenBrowser(server, withApiHeaders: false));
        await tab.Session.LoadAsync();
        var draft = await CreateAsync(browser, new("new"));
        draft = await SaveAsync(browser, draft, new(new(null, user.Address), [new(null, "ann@example.org"), new(null, "typo@nobody.test")], [], [], "For three", "<p>Hello</p>"));
        await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Failed);
        await tab.Outbox.LoadAsync();
        var failed = Assert.Single(tab.Outbox.Notices);
        Assert.Equal(["typo@nobody.test"], tab.Outbox.FindRefused(failed));
        Assert.DoesNotContain(server.Submission.Received, message => message.From == user.Address);
        Assert.True(await tab.Outbox.SendWithoutRefusedAsync(failed, undoSeconds: 0));
        await WaitAsync(browser, tab.Outbox.Notices.Single(item => item.State != SendStates.Failed).Id, SendStates.Done);
        Assert.Equal(["ann@example.org"], Assert.Single(server.Submission.Received, message => message.From == user.Address).Recipients);

        // Without anybody left there is nothing to send.
        await WaitAsync(browser, (await SendAsync(browser, await WriteAsync(browser, user.Address, "only@nobody.test"))).Id, SendStates.Failed);
        await tab.Outbox.LoadAsync();
        Assert.Empty(tab.Outbox.FindRefused(tab.Outbox.Notices.Single(item => item.State == SendStates.Failed)));
    }

    private static MimeMessage WithFile(string subject)
    {
        var builder = new BodyBuilder { TextBody = "See the file" };
        builder.Attachments.Add("report.txt", "numbers"u8.ToArray(), new ContentType("text", "plain"));
        var letter = MailServer.Letter(subject);
        letter.Body = builder.ToMessageBody();
        return letter;
    }

    private static async Task<string> ListSubjectsAsync(HttpClient browser, string role)
    {
        var folder = (await GetAsync(browser, "folders", CowlookJsonContext.Default.FolderListResponse)).Items.Single(folder => folder.Role == role);
        using var response = await browser.PostAsJsonAsync("api/v1/messages/query", new MessageQuery(new([folder.Id])), CowlookJsonContext.Default.MessageQuery, TestContext.Current.CancellationToken);
        return string.Join(", ", (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.MessageWindow, TestContext.Current.CancellationToken))!.Items.Select(item => item.Message.Subject));
    }

    /// <summary>Whoever gets no connection within five seconds is told so and asks again. On a slow machine that is no failure.</summary>
    private static async Task<T> PatientlyAsync<T>(Func<Task<T>> work)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await work();
            }
            catch (BackEndUnavailableException) when (attempt < 12)
            {
                await Task.Delay(200, TestContext.Current.CancellationToken);
            }
        }
    }

    private async Task EventuallyAsync(Func<Task<bool>> condition, int seconds = 30, Func<string>? describe = null)
    {
        for (var attempt = 0; !await condition(); attempt++)
        {
            Assert.True(attempt < seconds * 5, $"It has not happened in time. {describe?.Invoke()}");
            await Task.Delay(200, _token);
        }
    }

    private async Task<(TestUser User, HttpClient Browser, Draft Draft)> OpenForeignDraftAsync()
    {
        var user = await TestUser.SignInAsync(server);
        await user.DeliverAsync(server, "Drafts", WithFile("From the phone"));
        var browser = user.OpenBrowser(server);
        var draft = await CreateAsync(browser, new("open", (await FindFirstAsync(browser, "drafts")).Id));
        Assert.Equal(["report.txt"], draft.Attachments.Select(attachment => attachment.Name));
        return (user, browser, draft);
    }

    private WebApplicationFactory<Program> Hook(string database, params (string Key, string Value)[] settings) => server.StartAnother(database, null, settings).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
    {
        var (stores, transport) = (services.Last(service => service.ServiceType == typeof(IMailStoreFactory)), services.Last(service => service.ServiceType == typeof(IMailTransport)));
        services.AddSingleton(provider => new CountingStores((IMailStoreFactory)Create(provider, stores)));
        services.AddSingleton(provider => new HookedTransport((IMailTransport)Create(provider, transport)));
        services.AddSingleton<IMailStoreFactory>(provider => provider.GetRequiredService<CountingStores>());
        services.AddSingleton<IMailTransport>(provider => provider.GetRequiredService<HookedTransport>());

        static object Create(IServiceProvider provider, ServiceDescriptor service) =>
            service.ImplementationInstance ?? service.ImplementationFactory?.Invoke(provider) ?? ActivatorUtilities.CreateInstance(provider, service.ImplementationType!);
    }));
}
