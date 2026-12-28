using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>The to-do list and the address books of the browser application against the real API and a real calendar server.</summary>
public sealed class ClientTaskTests(CowlookServer server)
{
    private static readonly string[] Names = ["a", "b", "c"];
    private static readonly string[] People = ["Zoe Adler", "Ben Carter", "Bea Curie"];
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_day_with_the_to_do_list()
    {
        var (user, tab) = await OpenAsync();
        using var closing = tab;
        var tasks = tab.Tasks;
        await tasks.OpenAsync();
        Assert.Equal((TaskPlace.MyDay, true, null), (tasks.Place, tasks.IsLoaded, tasks.Problem));
        Assert.True(tasks.TargetList is { IsDefault: true });
        Assert.True(tasks.CanCreateLists);

        // In My Day a task belongs to today. It has a date, a reminder and steps like every other.
        var tomorrow = tasks.Today.AddDays(1);
        Assert.True(await tasks.AddAsync(new("Paint the fence", Due: tomorrow, RemindAt: tomorrow.ToDateTime(new(9, 0)))));
        var task = Assert.Single(tasks.Open);
        Assert.Equal((tasks.Today, tomorrow, true, 1), (task.MyDay, task.Due!.Date, task.HasReminder, tasks.CountOf(TaskPlace.MyDay)));
        await tasks.SelectAsync(task);
        Assert.True(tasks.IsSelectedLoaded);
        Assert.Equal(tomorrow.ToDateTime(new(9, 0)), TaskReminders.TimeOf(Assert.Single(tasks.Selected!.Reminders), task.Due, null, tasks.Zone));
        Assert.True(await tasks.EditAsync(new(Steps: [new("Buy paint"), new("Find a brush")], Notes: "White")));
        Assert.True(await tasks.EditAsync(new(Steps: [new("Buy paint", true), new("Find a brush")])));
        Assert.Equal(("White", 2, 1), (tasks.Selected!.Notes, tasks.Open[0].StepCount, tasks.Open[0].CompletedStepCount));
        Assert.True(await tasks.EditAsync(TaskChanges.SetMyDay(false, tasks.Today)));
        Assert.Empty(tasks.Open);
        Assert.NotNull(tasks.Selected);
        Assert.Equal(("Paint the fence", "recent"), (Assert.Single(tasks.Suggestions).Task.Title, tasks.Suggestions[0].Reason));
        Assert.True(await tasks.ChangeAsync(tasks.Suggestions[0].Task, TaskChanges.SetMyDay(true, tasks.Today)));
        Assert.Single(tasks.Open);
        Assert.Empty(tasks.Suggestions);

        // What is done stays visible below the rest and can be taken back.
        await tasks.SetCompletedAsync(tasks.Open[0], true);
        Assert.Equal((0, 1), (tasks.Open.Count, tasks.CompletedTotal));
        await tasks.SetCompletedAsync(tasks.Completed[0], false);
        Assert.Equal((1, 0), (tasks.Open.Count, tasks.CompletedTotal));

        // A list of its own, and the task moves there.
        await tasks.CreateListAsync("Garden", "#107c10");
        Assert.Equal(("Garden", "#107c10", 0), (tasks.List!.Name, tasks.List.Color.ToLowerInvariant(), tasks.List.OpenCount));
        var garden = tasks.Place;
        await tasks.ShowAsync(TaskPlace.All);
        await tasks.MoveAsync(tasks.Open[0], garden.ListId!.Value);
        await tasks.ShowAsync(garden);
        Assert.Equal(("Paint the fence", 1), (Assert.Single(tasks.Open).Title, tasks.List.OpenCount));

        // By hand: the newest is on top until somebody says otherwise.
        foreach (var name in Names)
        {
            Assert.True(await tasks.AddAsync(new(name)));
        }

        Assert.Equal(["c", "b", "a", "Paint the fence"], tasks.Open.Select(row => row.Title));
        await tasks.ArrangeAsync(tasks.Open[0], 2);
        Assert.Equal(["b", "a", "c", "Paint the fence"], tasks.Open.Select(row => row.Title));
        await tasks.ArrangeAsync(tasks.Open[3], 0);
        Assert.Equal((null, "Paint the fence b a c"), (tasks.Problem, string.Join(' ', tasks.Open.Select(row => row.Title))));

        using var other = new ClientTests.Tab(user.OpenBrowser(server, withApiHeaders: false));
        await other.Session.LoadAsync();
        await other.Tasks.OpenAsync();
        await other.Tasks.ShowAsync(garden);
        Assert.Equal(["Paint the fence", "b", "a", "c"], other.Tasks.Open.Select(row => row.Title));
        await other.Tasks.SearchAsync("PAINT");
        Assert.Equal("Paint the fence", Assert.Single(other.Tasks.Open).Title);

        await tasks.DeleteListAsync(garden.ListId.Value);
        Assert.Equal((null, TaskPlace.All, 0), (tasks.Problem, tasks.Place, tasks.CountOf(TaskPlace.All)));
        Assert.False(tab.HasLeft);
    }

    [Fact]
    public async Task A_task_that_repeats_goes_on_with_its_next_day()
    {
        var (_, tab) = await OpenAsync();
        using var closing = tab;
        var tasks = tab.Tasks;
        await tasks.OpenAsync();
        await tasks.ShowAsync(TaskPlace.Planned);
        var monday = TaskDates.NextWeek(tasks.Today);

        // Added on any day, it begins on the first one that fits.
        Assert.True(await tasks.AddAsync(new("Water the plants", Due: monday.AddDays(-2), RemindAt: monday.ToDateTime(new(8, 0)), Recurrence: TaskRepetition.Create("weekly", monday))));
        var task = Assert.Single(tasks.Open);
        Assert.Equal((monday, true), (task.Due!.Date, task.IsRecurring));
        await tasks.SelectAsync(task);
        Assert.Equal((-480, "weekly"), (Assert.Single(tasks.Selected!.Reminders).MinutesBefore, TaskRepetition.PresetOf(tasks.Selected.Recurrence, monday)));

        await tasks.SetCompletedAsync(task, true);
        Assert.Equal((monday.AddDays(7), monday), (Assert.Single(tasks.Open).Due!.Date, Assert.Single(tasks.Completed).Due!.Date));
        Assert.Equal(monday.AddDays(7), tasks.Selected!.Summary.Due!.Date);

        // Another day takes the rule along, and an earlier start of the series does not stand in the way.
        Assert.True(await tasks.EditAsync(TaskChanges.SetDue(tasks.Selected, monday.AddDays(9), tasks.Zone)));
        Assert.Equal((null, monday.AddDays(9)), (tasks.Problem, tasks.Selected.Summary.Due!.Date));
        Assert.Equal(["wednesday"], tasks.Selected.Recurrence!.Pattern!.DaysOfWeek!);
        Assert.True(await tasks.EditAsync(TaskChanges.SetRecurrence(tasks.Selected, null, tasks.Today, tasks.Zone)));
        Assert.Equal((false, monday.AddDays(9)), (tasks.Selected.Summary.IsRecurring, tasks.Selected.Summary.Due!.Date));
        Assert.True(await tasks.EditAsync(TaskChanges.SetDue(tasks.Selected, null, tasks.Zone)));
        Assert.Null(tasks.Selected.Summary.Due);
        Assert.NotNull(Assert.Single(tasks.Selected.Reminders).At);
        await tasks.DeleteAsync(tasks.Selected.Summary);
        Assert.Equal((null, 0), (tasks.Selected, tasks.Open.Count));
    }

    [Fact]
    public async Task Two_tabs_do_not_overwrite_each_other()
    {
        var (user, tab) = await OpenAsync();
        using var closing = tab;
        using var other = new ClientTests.Tab(user.OpenBrowser(server, withApiHeaders: false));
        await other.Session.LoadAsync();
        await tab.Tasks.OpenAsync();
        Assert.True(await tab.Tasks.AddAsync(new("Shared")));
        await other.Tasks.OpenAsync();
        await tab.Tasks.SelectAsync(tab.Tasks.Open[0]);
        await other.Tasks.SelectAsync(other.Tasks.Open[0]);

        // The first tab does not hear of this, because it does not listen to the stream.
        Assert.True(await other.Tasks.EditAsync(new(Notes: "from the other tab")));
        Assert.True(await tab.Tasks.EditAsync(new(Title: "Shared by two")));
        Assert.Equal(("Shared by two", "from the other tab"), (tab.Tasks.Selected!.Summary.Title, tab.Tasks.Selected.Notes));
        Assert.False(await other.Tasks.EditAsync(new(Title: "Mine")));
        Assert.Equal((ProblemCodes.StateMismatch, "Shared by two"), (other.Tasks.Problem, other.Tasks.Selected!.Summary.Title));
        await other.Tasks.ResolveConflictAsync(keepsMine: true);
        Assert.Equal((null, "Mine"), (other.Tasks.Problem, other.Tasks.Selected!.Summary.Title));

        // With the stream it follows by itself.
        var seen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        tab.Tasks.Changed += () => _ = tab.Tasks.Open.Any(row => row.Title == "Third") && seen.TrySetResult();
        var listening = tab.Live.RunAsync();
        await Task.Delay(500, _token);
        Assert.True(await other.Tasks.AddAsync(new("Third")));
        await seen.Task.WaitAsync(Patience, _token);
        Assert.Contains(tab.Tasks.Open, row => row.Title == "Mine");
        await tab.Session.SignOutAsync();
        await listening.WaitAsync(Patience, _token);
    }

    [Fact]
    public async Task A_message_becomes_a_task_without_opening_the_list()
    {
        var (_, tab) = await OpenAsync();
        using var closing = tab;
        Assert.True(await tab.Tasks.AddAsync(new("Budget", Notes: "From: Ben <ben@example.org>", IsForPlace: false)));
        await tab.Tasks.OpenAsync();
        Assert.Empty(tab.Tasks.Open);
        await tab.Tasks.ShowAsync(TaskPlace.All);
        Assert.Equal(("Budget", true, null, null), (Assert.Single(tab.Tasks.Open).Title, tab.Tasks.Open[0].HasNotes, tab.Tasks.Open[0].Due, tab.Tasks.Open[0].MyDay));
    }

    [Fact]
    public async Task People_are_found_created_changed_and_deleted()
    {
        var (user, tab) = await OpenAsync();
        using var closing = tab;
        await CalendarSamples.CreateBookAsync(user.Address, "people");
        foreach (var (index, name) in People.Index())
        {
            await DavServer.Current.PutAsync(user.Address, $"{user.Address}/people/{index}.vcf", CalendarSamples.Contact($"uid-{index}", name, "TEL:+49 30 1", $"EMAIL:{index}@example.org"), "text/vcard; charset=utf-8");
        }

        await user.SynchronizeCalendarsAsync(server);
        var contacts = tab.Contacts;
        await contacts.OpenAsync();
        var (rows, total) = await contacts.ReadAsync(0, 50, _token);
        Assert.Equal((3, "Zoe Adler", "Ben Carter", "Bea Curie"), (total, rows[0]!.DisplayName, rows[1]!.DisplayName, rows[2]!.DisplayName));
        Assert.Equal(1, contacts.Letters["C"]);

        var form = new ContactForm { Given = "Ada", Family = "Lovelace", Company = "Engines Ltd", Emails = [new() { Text = "ada@example.org" }], Phones = [new() { Text = "+44 20 1", Kind = "mobile" }, new()] };
        Assert.True(await contacts.CreateAsync(contacts.TargetBook!.Id, form.ToDraft()));
        var ada = contacts.Selected!;
        Assert.Equal(("Ada Lovelace", "ada@example.org", "mobile"), (ada.Summary.DisplayName, ada.Summary.Email, Assert.Single(ada.Phones).Kind));
        Assert.Equal(4, (await contacts.ReadAsync(0, 50, _token)).Total);

        // Two tabs change different things, then the same.
        using var other = new ClientTests.Tab(user.OpenBrowser(server, withApiHeaders: false));
        await other.Session.LoadAsync();
        await other.Contacts.OpenAsync();
        await other.Contacts.SelectAsync(ada.Summary.ContactId);
        form = ContactForm.From(ada);
        form.JobTitle = "Programmer";
        Assert.True(await contacts.ChangeAsync(ada, form.ToChange(ada)!));
        var theirs = other.Contacts.Selected!;
        form = ContactForm.From(theirs);
        (form.Family, form.Notes) = ("Byron", "Countess");
        Assert.True(await other.Contacts.ChangeAsync(theirs, form.ToChange(theirs)!));
        Assert.Equal(("Ada Byron", "Programmer", "Countess"), (other.Contacts.Selected!.Summary.DisplayName, other.Contacts.Selected.JobTitle, other.Contacts.Selected.Notes));
        Assert.False(await contacts.ChangeAsync(contacts.Selected!, new(Notes: "Mathematician")));
        Assert.Equal((ProblemCodes.StateMismatch, "Countess"), (contacts.Problem, contacts.Selected!.Notes));

        await contacts.ShowAsync(null, "byron");
        Assert.Equal("Ada Byron", Assert.Single((await contacts.ReadAsync(0, 50, _token)).Rows)!.DisplayName);
        Assert.True(await contacts.DeleteAsync(contacts.Selected.Summary));
        Assert.Equal((0, null), ((await contacts.ReadAsync(0, 50, _token)).Total, contacts.Selected));
        await contacts.ShowAsync(null, "");
        Assert.Equal(3, (await contacts.ReadAsync(0, 50, _token)).Total);
    }

    [Fact]
    public async Task A_contact_has_an_address_and_a_birthday_and_a_book_of_its_own()
    {
        var (user, tab) = await OpenAsync();
        using var closing = tab;
        await CalendarSamples.CreateBookAsync(user.Address, "people");
        await user.SynchronizeCalendarsAsync(server);
        var contacts = tab.Contacts;
        await contacts.OpenAsync();
        Assert.True(await contacts.CreateBookAsync("Harbour"));
        Assert.Equal((null, "Harbour"), (contacts.Problem, contacts.TargetBook!.Name));

        var form = new ContactForm { Given = "Ada", Family = "Lovelace", BirthDay = 10, BirthMonth = 12, Addresses = [new() { Street = "Quay 1", PostalCode = "20457", City = "Hamburg" }] };
        Assert.True(await contacts.CreateAsync(contacts.BookId!.Value, form.ToDraft()));
        Assert.Equal((new ContactBirthday(12, 10), "Hamburg", "home"), (contacts.Selected!.Birthday, Assert.Single(contacts.Selected.Addresses!).City, contacts.Selected.Addresses![0].Use));

        // What the server has made of it is what the form begins with, so nothing seems to have changed.
        form = ContactForm.From(contacts.Selected);
        Assert.Null(form.ToChange(contacts.Selected));
        (form.BirthYear, form.Addresses[0].Country) = (1815, "Germany");
        Assert.True(await contacts.ChangeAsync(contacts.Selected, form.ToChange(contacts.Selected)!));
        Assert.Equal((1815, "Germany", "20457"), (contacts.Selected.Birthday!.Year, contacts.Selected.Addresses![0].Country, contacts.Selected.Addresses[0].PostalCode));
        form = ContactForm.From(contacts.Selected);
        (form.BirthDay, form.BirthMonth, form.BirthYear) = (null, null, null);
        form.Addresses.Clear();
        Assert.True(await contacts.ChangeAsync(contacts.Selected, form.ToChange(contacts.Selected)!));
        Assert.Equal((null, 0), (contacts.Selected.Birthday, contacts.Selected.Addresses!.Count));
    }

    [Fact]
    public async Task Flagged_messages_of_all_folders_stand_beside_the_tasks()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("Harbour plan"), MailServer.Letter("Coastal survey"), MailServer.Letter("Minutes"));
        using var tab = new ClientTests.Tab(user.OpenBrowser(server, withApiHeaders: false));
        await tab.Session.LoadAsync();
        await tab.Mail.ReadAsync(0, 50, _token);
        foreach (var subject in new[] { "Harbour plan", "Minutes" })
        {
            await tab.Mail.ReadAsync(0, 50, _token);
            await tab.Mail.ApplyToMessagesAsync([tab.Mail.LoadedRows.Single(row => row.Message.Subject == subject).Message], new("setFlagged", true));
        }

        await tab.Mail.ReadAsync(0, 50, _token);
        await tab.Mail.ApplyToMessagesAsync([tab.Mail.LoadedRows.Single(row => row.Message.Subject == "Harbour plan").Message], new("archive"));
        await tab.Mail.RefreshFoldersAsync();

        await tab.Flagged.OpenAsync();
        Assert.Equal(["Harbour plan", "Minutes"], tab.Flagged.Messages.Select(message => message.Subject!).Order());
        var archived = tab.Flagged.Messages.Single(message => message.Subject == "Harbour plan");
        Assert.Equal("archive", tab.Mail.Folders.Single(folder => folder.Id == archived.FolderId).Role);

        await tab.Flagged.SetFlaggedAsync(archived, false);
        Assert.Equal((false, 1, "Harbour plan"), (tab.Flagged.HasWriteError, tab.Flagged.Total, Assert.Single(tab.Flagged.Done).Subject));
        Assert.False(Assert.Single(await tab.Mail.FindMessagesAsync([archived.Id])).IsFlagged);
        await tab.Flagged.SetFlaggedAsync(archived, true);
        Assert.Equal((2, 0), (tab.Flagged.Total, tab.Flagged.Done.Count));
        Assert.True(Assert.Single(await tab.Mail.FindMessagesAsync([archived.Id])).IsFlagged);
    }

    /// <summary>Somebody with a calendar, whose content is known when this returns.</summary>
    private async Task<(TestUser User, ClientTests.Tab Tab)> OpenAsync()
    {
        var user = await TestUser.SignInAsync(server);
        await CalendarSamples.CreateCalendarAsync(user.Address, "tasks");
        await user.SynchronizeCalendarsAsync(server);
        var tab = new ClientTests.Tab(user.OpenBrowser(server, withApiHeaders: false));
        await tab.Session.LoadAsync();
        return (user, tab);
    }
}
