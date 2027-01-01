using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>The services of the browser application against the real API.</summary>
public sealed class ClientTests(CowlookServer server)
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_tab_reads_mail_acts_on_it_and_undoes_it()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("Harbour plan"), MailServer.Letter("Coastal survey"), MailServer.Letter("Minutes"));
        using var tab = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await tab.Session.LoadAsync();
        Assert.True(tab.Session.IsReady);
        Assert.Equal(user.Address, tab.Session.DisplayName);
        Assert.Equal((3, 3), (tab.Mail.Total, Inbox().Unread));
        var (entries, total) = await tab.Mail.ReadAsync(0, 50, _token);
        Assert.Equal((4, 4), (entries.Count, total));
        Assert.Equal("month:2026-12", entries[0].GroupKey?.Replace("thisMonth", "month:2026-12").Replace("lastMonth", "month:2026-12"));
        Assert.Equal(["Minutes", "Coastal survey", "Harbour plan"], entries.Skip(1).Select(entry => entry.Row!.Message.Subject));

        await tab.Mail.ShowAsync(new("COASTAL", IsEverywhere: false));
        Assert.Equal(1, tab.Mail.Total);
        var row = Assert.Single(tab.Mail.LoadedRows);
        await tab.Mail.ApplyAsync([row.RowId], new("archive"));
        await tab.Mail.RefreshFoldersAsync();
        Assert.Empty((await tab.Mail.ReadAsync(0, 50, _token)).Entries);
        Assert.Equal(2, Inbox().Total);
        Assert.True(tab.Mail.CanUndo);
        await tab.Mail.UndoAsync();
        await tab.Mail.RefreshFoldersAsync();
        await tab.Mail.ReadAsync(0, 50, _token);
        Assert.Equal(row.Message.Id, Assert.Single(tab.Mail.LoadedRows).Message.Id);
        Assert.Equal(3, Inbox().Total);
        Assert.False(tab.HasLeft);

        Contracts.FolderSummary Inbox() => tab.Mail.Folders.Single(folder => folder.Role == "inbox");
    }

    [Fact]
    public async Task What_came_since_somebody_looked_is_counted_without_what_they_saw()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("One"), MailServer.Letter("Two"), MailServer.Letter("Three"));
        using var tab = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await tab.Session.LoadAsync();
        await tab.Mail.ReadAsync(0, 50, _token);
        var oldest = tab.Mail.LoadedRows.Min(row => row.Message.ReceivedAt);
        var seen = tab.Mail.LoadedRows.First(row => row.Message.ReceivedAt == oldest).Message.Id;
        Assert.Equal(2, await tab.Mail.CountSinceAsync(oldest, new HashSet<Guid> { seen }));

        // One that is gone meanwhile was seen, but is not among them any more.
        Assert.Equal(3, await tab.Mail.CountSinceAsync(oldest, new HashSet<Guid> { Guid.NewGuid() }));
        Assert.Equal(0, await tab.Mail.CountSinceAsync(DateTimeOffset.UtcNow.AddYears(5), new HashSet<Guid>()));
        await tab.Mail.ShowAsync(new("One"));
        Assert.Equal(0, await tab.Mail.CountSinceAsync(oldest, new HashSet<Guid>()));
    }

    [Fact]
    public async Task A_search_goes_through_all_folders_and_into_the_messages()
    {
        var hidden = MailServer.Letter("Minutes", $"{new string('x', 3000)}\r\nThe herring arrives on Friday.");
        var user = await TestUser.SignInAsync(server, hidden, MailServer.Letter("Lunch"));
        await user.DeliverAsync(server, "Archive", MailServer.Letter("Herring prices"));
        await user.DeliverAsync(server, "Trash", MailServer.Letter("Herring spam"));
        using var tab = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await tab.Session.LoadAsync();

        // At once what is known here, a moment later what the mail server finds.
        await tab.Mail.ShowAsync(new("herring"));
        Assert.True(tab.Mail.IsAcrossFolders);
        Assert.Equal(["Herring prices"], tab.Mail.LoadedRows.Select(row => row.Message.Subject));
        tab.Mail.ExtendSearch();
        await tab.Mail.ReadAsync(0, 50, _token);
        Assert.Equal(["Herring prices", "Minutes"], tab.Mail.LoadedRows.Select(row => row.Message.Subject).Order());

        // One command for hits in two folders, and one step back.
        await tab.Mail.ApplyAsync([.. tab.Mail.LoadedRows.Select(row => row.RowId)], new("delete"));
        await tab.Mail.ReadAsync(0, 50, _token);
        Assert.Equal(0, tab.Mail.Total);
        await tab.Mail.UndoAsync();
        await tab.Mail.ReadAsync(0, 50, _token);
        Assert.Equal(2, tab.Mail.Total);
    }

    [Fact]
    public async Task A_sender_is_cleaned_up_or_blocked_and_labels_get_keywords_people_can_read()
    {
        var letters = Enumerable.Range(1, 5).Select(number => MailServer.Letter($"Offer {number}", from: "Shop <news@shop.example>")).ToArray();
        var user = await TestUser.SignInAsync(server, [.. letters, MailServer.Letter("Private", from: "Other <more-news@shop.example>")]);
        using var tab = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await tab.Session.LoadAsync();

        // Somebody whose address only ends the same is somebody else.
        Assert.Equal(4, await tab.Mail.SweepAsync("news@shop.example", new("delete"), keepsLatest: true, olderThan: null));
        await tab.Mail.ReadAsync(0, 50, _token);
        Assert.Equal(["Offer 5", "Private"], tab.Mail.LoadedRows.Select(row => row.Message.Subject).Order());
        await tab.Mail.UndoAsync();
        await tab.Mail.ReadAsync(0, 50, _token);
        Assert.Equal(6, tab.Mail.Total);

        Assert.True(await tab.Filters.BlockSenderAsync("news@shop.example", "Blocked"));
        Assert.True(await tab.Filters.BlockSenderAsync("ads@shop.example", "Blocked"));
        Assert.True(await tab.Filters.BlockSenderAsync("NEWS@shop.example", "Blocked"));
        Assert.Equal(["news@shop.example", "ads@shop.example"], Assert.Single(tab.Filters.Rules!.Items).Conditions[0].Addresses);

        await tab.Categories.LoadAsync();
        Assert.Equal(["$label1", "$label2", "$label3", "$label4", "$label5"], tab.Categories.Items.Select(category => category.Keyword));
        Assert.True(await tab.Categories.AddAsync("Größe & Räume", "#038387"));
        Assert.True(await tab.Categories.AddAsync("Grosse Raume", "#038387"));
        Assert.True(await tab.Categories.AddAsync("重要", "#038387"));
        Assert.Equal(["grosse-raume", "grosse-raume-2", "label"], tab.Categories.Items.Skip(5).Select(category => category.Keyword));
    }

    [Fact]
    public async Task Search_folders_count_and_an_ignored_conversation_gets_a_rule_the_server_accepts()
    {
        var question = MailServer.Letter("Budget");
        var answer = MailServer.Letter("Re: Budget", from: "Anna <anna@example.org>");
        answer.InReplyTo = question.MessageId;
        answer.References.Add(question.MessageId!);
        var user = await TestUser.SignInAsync(server, question, answer, MailServer.Letter("Budget party", from: "Anna <anna@example.org>"));
        using var tab = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await tab.Session.LoadAsync();
        await tab.Mail.ReadAsync(0, 50, _token);
        var inbox = tab.Mail.Folder!.Id;
        MessageCountQuery[] lists =
        [
            new(new([inbox]), new(Text: "budget", IsUnread: true)), new(new([inbox]), new(From: "anna@example.org", Subject: "party")),
            new(new([inbox]), new(IsUnread: false)), new(new([inbox, Guid.CreateVersion7()])), new(new())
        ];
        Assert.Equal([3, 1, 0, null, null], await tab.MailRepository.CountAsync(lists, _token));

        var last = tab.Mail.LoadedRows.Single(row => row.Thread!.MessageCount == 2).Message;
        var detail = await tab.MailRepository.GetAsync(last.Id, _token);
        Assert.Equal((answer.MessageId, question.MessageId), (detail.InternetMessageId, Assert.Single(detail.References)));

        var filing = new FilingService(tab.MailRepository, tab.Mail, tab.Filters, tab.ClientSession);
        Assert.True(await filing.IgnoreAsync(last, "Ignored"));
        Assert.Equal([question.MessageId!, answer.MessageId!], Assert.Single(tab.Filters.Rules!.Items).Conditions[0].Values!);
        Assert.True(filing.IsIgnored(detail));
        await tab.Mail.ReadAsync(0, 50, _token);
        Assert.Equal(["Budget party"], tab.Mail.LoadedRows.Select(row => row.Message.Subject));
        Assert.True(await filing.StopIgnoringAsync(last));
        await tab.Mail.ReadAsync(0, 50, _token);
        Assert.Equal((2, 0), (tab.Mail.Total!.Value, tab.Filters.Rules!.Items.Count));
    }

    [Fact]
    public async Task A_conversation_opens_with_all_its_messages_and_follows_changes()
    {
        var question = MailServer.Letter("Budget");
        var answer = MailServer.Letter("Re: Budget", from: "Anna <anna@example.org>");
        answer.InReplyTo = question.MessageId;
        var user = await TestUser.SignInAsync(server, question, answer);
        using var tab = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await tab.Session.LoadAsync();
        await tab.Mail.ReadAsync(0, 50, _token);
        var row = Assert.Single(tab.Mail.LoadedRows);
        Assert.Equal((2, 2, "Anna, Ben Carter"), (row.Thread!.MessageCount, row.Thread.UnreadCount, string.Join(", ", row.Thread.Senders)));

        await tab.Reading.OpenAsync(row);
        Assert.Equal(["Re: Budget", "Budget"], tab.Reading.Messages.Select(message => message.Subject));
        Assert.All(tab.Reading.Messages, message => Assert.True(tab.Reading.IsExpanded(message.Id)));
        await tab.Mail.ApplyAsync([row.RowId], new("setRead", true));
        await tab.Reading.RefreshAsync();
        Assert.All(tab.Reading.Messages, message => Assert.False(message.IsUnread));
    }

    [Fact]
    public async Task What_happens_elsewhere_appears_in_an_open_tab()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("First"));
        using var tab = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await tab.Session.LoadAsync();
        var arrived = new TaskCompletionSource<IReadOnlyList<Guid>>(TaskCreationOptions.RunContinuationsAsynchronously);
        tab.Live.NewMail += ids => arrived.TrySetResult(ids);
        var listening = tab.Live.RunAsync();
        await Task.Delay(500, _token);

        // Nobody tells cowlook about this one: the engine watches the inbox by itself.
        var letter = MailServer.Letter("Second");
        letter.Date = DateTimeOffset.UtcNow;
        await MailServer.Current.DeliverAsync(user.Address, "INBOX", letter);
        var id = Assert.Single(await arrived.Task.WaitAsync(TimeSpan.FromSeconds(20), _token));
        await tab.Mail.ReadAsync(0, 50, _token);
        Assert.Contains(tab.Mail.LoadedRows, row => row.Message.Id == id && row.Message.Subject == "Second");

        using var other = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await other.Session.LoadAsync();
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        tab.Settings.Changed += () => changed.TrySetResult();
        await other.Settings.SetThemeAsync("dark");
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(10), _token);
        Assert.Equal("dark", tab.Settings.Theme);

        // Rules are followed only where somebody looks at them.
        await tab.Filters.LoadAsync();
        await other.Filters.LoadAsync();
        var followed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        tab.Filters.Changed += () =>
        {
            if (tab.Filters.Rules is { Items.Count: 1 } && tab.Filters.Forwarding is { Enabled: true })
            {
                followed.TrySetResult();
            }
        };
        Assert.True(await other.Filters.SaveRuleAsync(new("Mine", true, "all", [new(RuleConditionTypes.All)], [], [new(RuleActionTypes.Flag)], StopProcessing: true)));
        Assert.True(await other.Filters.SaveForwardingAsync(new(true, ["else@example.org"])));
        await followed.Task.WaitAsync(TimeSpan.FromSeconds(10), _token);
        Assert.Equal("else@example.org", Assert.Single(tab.Filters.Rules!.RedirectTargets).Address);

        // Both tabs belong to one session. Signing out in one of them makes the other leave by itself.
        await other.Session.SignOutAsync();
        await listening.WaitAsync(TimeSpan.FromSeconds(10), _token);
        Assert.True(tab.HasLeft);
    }

    [Fact]
    public async Task An_added_mailbox_comes_and_goes_in_every_tab_and_a_message_leaves_from_the_one_that_is_chosen()
    {
        var other = $"{Guid.NewGuid():N}@example.test";
        var user = await TestUser.SignInAsync(server);
        using var tab = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        using var second = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await tab.Session.LoadAsync();
        await second.Session.LoadAsync();
        _ = second.Live.RunAsync();
        await Task.Delay(500, _token);
        Assert.False(tab.Accounts.HasSeveral);

        await tab.Accounts.LoadServersAsync();
        var id = Guid.CreateVersion7();
        Assert.Contains("partner", tab.Accounts.Servers.Select(offered => offered.Id));
        Assert.Equal(ProblemCodes.CredentialsRefused, await tab.Accounts.LinkAsync(new(id, "partner", other, "wrong")));
        Assert.Null(await tab.Accounts.LinkAsync(new(id, "partner", other, MailServer.Password)));
        Assert.Equal([user.Address, other], tab.Accounts.Accounts.Select(account => account.Address));
        Assert.Equal((true, false), (tab.Accounts.HasRules(user.Account.AccountId.Value), tab.Accounts.HasRules(id)));
        await EventuallyAsync(() => second.Mail.Folders.Any(folder => folder.AccountId == id && folder.Role == "inbox"));
        Assert.Equal(user.Account.AccountId.Value, second.Mail.Folders[0].AccountId);

        // A message begins in the own mailbox, and the sender takes it to the other one.
        await second.Senders.LoadAsync();
        await second.Compose.OpenAsync(new DraftSeed("new"));
        var session = second.Compose.Active!;
        Assert.Equal(user.Account.AccountId.Value, session.AccountId);
        await second.Compose.SetSenderAsync(session, new(null, other));
        Assert.Equal((id, SenderState.Confirmed), (session.AccountId, session.SenderState));
        second.Compose.Edit(session, content => content with { To = [new(null, "ann@example.org")], Subject = "From there" });
        Assert.True(await second.Compose.SaveAsync(session));

        // A typed address belongs to the mailbox the message is in.
        await second.Compose.SetSenderAsync(session, new(null, "somebody@denied.test"));
        Assert.Equal((id, SenderState.Denied), (session.AccountId, session.SenderState));
        await second.Compose.DiscardAsync(session);

        Assert.Null(await tab.Accounts.UnlinkAsync(id));
        await EventuallyAsync(() => !second.Accounts.HasSeveral && second.Mail.Folders.All(folder => folder.AccountId != id));
        Assert.Null(tab.Accounts.Find(id));
        Assert.Equal(ProblemCodes.PolicyViolation, await tab.Accounts.UnlinkAsync(user.Account.AccountId.Value));

        async Task EventuallyAsync(Func<bool> condition)
        {
            for (var attempt = 0; !condition(); attempt++)
            {
                Assert.True(attempt < 150, "It has not happened in time.");
                await Task.Delay(100, _token);
            }
        }
    }

    [Fact]
    public async Task Settings_follow_the_user_and_tabs_do_not_overwrite_each_other()
    {
        var user = await TestUser.SignInAsync(server);
        using var first = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        using var second = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await first.Session.LoadAsync();
        await second.Session.LoadAsync();

        await first.Settings.SetThemeAsync("dark");
        await first.Settings.SetLanguageAsync("de");
        await first.Settings.SetDensityAsync("compact");
        await first.Settings.SetRowLayoutAsync("multiRow");
        await first.Settings.SetReadingPositionAsync("bottom");
        await second.Settings.SetPreviewLinesAsync(0);
        await first.Settings.SetSenderFirstAsync(false);
        await second.Settings.SetLeadingElementAsync("checkbox");

        using var third = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await third.Session.LoadAsync();
        foreach (var settings in new[] { second.Settings, third.Settings })
        {
            Assert.Equal(("dark", "de", "compact", "multiRow"), (settings.Theme, settings.Language, settings.Density, settings.RowLayout));
            Assert.Equal(("bottom", 0, false, "checkbox"),
                (settings.ReadingPosition, settings.PreviewLines, settings.SenderFirst, settings.LeadingElement));
        }
    }

    [Fact]
    public async Task Signing_out_empties_the_trash_only_for_whoever_wants_it()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("Kept"));
        await user.DeliverAsync(server, "Trash", MailServer.Letter("Old"), MailServer.Letter("Older"));
        using var tab = new Tab((await user.SignInAgainAsync(server)).OpenBrowser(server, withApiHeaders: false));
        await tab.Session.LoadAsync();
        await tab.Session.SignOutAsync();
        Assert.Equal(2, await server.Mail.CountAsync(user.Address, "Trash"));

        using var next = new Tab((await user.SignInAgainAsync(server)).OpenBrowser(server, withApiHeaders: false));
        await next.Session.LoadAsync();
        await next.Settings.SetReadingAsync(new(EmptiesTrash: true));
        await next.Session.SignOutAsync();
        Assert.Equal((0, 1), (await server.Mail.CountAsync(user.Address, "Trash"), await server.Mail.CountAsync(user.Address, "INBOX")));
    }

    [Fact]
    public async Task Signing_out_empties_the_tab_and_ends_the_session()
    {
        var user = await TestUser.SignInAsync(server);
        using var tab = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await tab.Session.LoadAsync();
        await tab.Session.SignOutAsync();
        Assert.True(tab.HasLeft);
        Assert.False(tab.Session.IsReady);
        Assert.Empty(tab.Mail.Folders);

        using var browser = user.OpenBrowser(server);
        using var page = await browser.GetAsync("mail", _token);
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
    }

    /// <summary>The same object graph that <c>Cowlook.Client</c> registers.</summary>
    [Fact]
    public async Task What_somebody_writes_is_kept_sent_and_can_be_taken_back()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("Question"));
        using var tab = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await tab.Session.LoadAsync();
        await tab.Mail.ReadAsync(0, 50, _token);
        var message = tab.Mail.LoadedRows[0].Message;

        // Opening an answer and closing it again leaves nothing behind.
        await tab.Compose.OpenAsync(new DraftSeed("reply", message.Id));
        await tab.Compose.ParkAsync();
        Assert.Empty(tab.Compose.Sessions);

        await tab.Compose.OpenAsync(new DraftSeed("reply", message.Id));
        var session = tab.Compose.Active!;
        Assert.Equal((SaveState.Untouched, SenderState.Confirmed, "ben@example.org"), (session.State, session.SenderState, session.To[0].Address));
        tab.Compose.Edit(session, content => content with { Html = "<p>Yes</p>", Cc = [new(null, "not an address")] });
        Assert.Equal((SaveState.Changed, true), (session.State, session.HasInvalidRecipients));
        await tab.Compose.ParkAsync();
        Assert.Equal(SaveState.Saved, session.State);
        Assert.Same(session, Assert.Single(tab.Compose.Sessions));

        // The same message in another tab: whoever saves last is asked.
        using var other = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await other.Session.LoadAsync();
        await other.Compose.OpenAsync(session.Id);
        other.Compose.Edit(other.Compose.Active!, content => content with { Subject = "Other" });
        Assert.True(await other.Compose.SaveAsync(other.Compose.Active!));
        tab.Compose.Edit(session, content => content with { Subject = "Mine", Cc = [] });
        Assert.False(await tab.Compose.SaveAsync(session));
        Assert.Equal(SaveState.Conflict, session.State);
        await tab.Compose.ResolveConflictAsync(session, keepsMine: true);
        Assert.Equal((SaveState.Saved, "Mine"), (session.State, session.Subject));

        // Ten seconds to change one's mind.
        Assert.True(await tab.Compose.SendAsync(session));
        Assert.Empty(tab.Compose.Sessions);
        var sent = Assert.Single(tab.Outbox.Notices);
        Assert.Equal("scheduled", sent.State);
        var draft = await tab.Outbox.CancelAsync(sent.Id);
        Assert.Empty(tab.Outbox.Notices);
        await tab.Compose.OpenAsync(draft!.Value);
        Assert.Equal("Mine", tab.Compose.Active!.Subject);
        await tab.Compose.DiscardAsync(tab.Compose.Active);
        Assert.Empty(tab.Compose.Sessions);
    }

    internal sealed class Tab : INavigator, IDisposable
    {
        private readonly HttpClient _http;
        private readonly ClientSession _session;

        public Tab(HttpClient http)
        {
            _http = http;
            _session = new(this);
            var api = new ApiClient(http, _session);
            MailRepository = new HttpMailRepository(api);
            Mail = new MailService(MailRepository, _session, TimeProvider.System);
            Settings = new SettingsService(new HttpSettingsRepository(api), _session);
            Accounts = new AccountService(new HttpAccountRepository(api), _session, this);
            Session = new SessionService(new HttpSessionRepository(api), Mail, Accounts, Settings, _session);
            Reading = new ReadingService(new HttpMailRepository(api), _session);
            Senders = new SenderService(new HttpSenderRepository(api), _session, Settings);
            Outbox = new OutboxService(new HttpComposeRepository(api), _session, TimeProvider.System);
            Compose = new ComposeService(new HttpComposeRepository(api), Senders, Outbox, Settings, _session, TimeProvider.System);
            Categories = new CategoryService(new HttpMailRepository(api), _session);
            Filters = new FilterService(new HttpFilterRepository(api), Mail, _session);
            Live = new LiveService(new HttpEventRepository(api), Mail, Reading, Settings, Compose, Outbox, Senders, Filters, Categories, Accounts, _session, TimeProvider.System);
            Calendar = new CalendarService(new HttpCalendarRepository(api), Settings, Live, _session, TimeProvider.System);
            Invitations = new InvitationService(new HttpInvitationRepository(api), new HttpCalendarRepository(api), Live, _session, TimeProvider.System);
            Reminders = new ReminderService(new HttpReminderRepository(api), Live, _session, TimeProvider.System);
            Tasks = new TaskService(new HttpTaskRepository(api), Live, _session, TimeProvider.System);
            Contacts = new ContactService(new HttpContactRepository(api), Live, _session);
            Flagged = new FlaggedMailService(new HttpMailRepository(api), Mail, Live, _session);
        }

        public HttpMailRepository MailRepository { get; }
        public ClientSession ClientSession => _session;
        public MailService Mail { get; }
        public AccountService Accounts { get; }
        public SettingsService Settings { get; }
        public ReadingService Reading { get; }
        public FilterService Filters { get; }
        public LiveService Live { get; }
        public CategoryService Categories { get; }
        public SenderService Senders { get; }
        public OutboxService Outbox { get; }
        public ComposeService Compose { get; }
        public SessionService Session { get; }
        public CalendarService Calendar { get; }
        public InvitationService Invitations { get; }
        public ReminderService Reminders { get; }
        public TaskService Tasks { get; }
        public ContactService Contacts { get; }
        public FlaggedMailService Flagged { get; }
        public bool HasLeft { get; private set; }

        public void Leave(string address) => HasLeft = true;

        public void Visit(string address) => HasLeft = true;

        public void Reload() => HasLeft = true;

        public void Dispose()
        {
            Reminders.Dispose();
            _session.Dispose();
            _http.Dispose();
        }
    }
}
