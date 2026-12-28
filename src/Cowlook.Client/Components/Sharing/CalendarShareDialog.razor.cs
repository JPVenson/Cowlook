using Cowlook.Client.Components.Mail;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Sharing;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Sharing;

/// <summary>Who else may use a calendar or a task list, which are the same at the server. Every change is made at once (specs/ui-05, section 11.8).</summary>
public sealed partial class CalendarShareDialog
{
    private IReadOnlyList<CalendarShare>? shares;
    private IReadOnlyList<MailAddress> people = [], added = [];
    private string preset = SharePresets.Read;
    private string? problem, opened;
    private Task before = Task.CompletedTask;
    private bool isBusy, isAdding, focusesHeading;
    private RecipientField? field;
    private ElementReference heading;

    [Inject] private ISharingService Sharing { get; set; } = default!;
    [Inject] private ISessionService Session { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public Guid CalendarId { get; set; }
    [Parameter, EditorRequired] public string Name { get; set; } = "";

    /// <summary>It is shown as a list of tasks.</summary>
    [Parameter] public bool IsList { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    private string Title => Text.Format("Share.title", Name);

    /// <summary>Opens the dialog in which the colleague adds it.</summary>
    private string Link => $"{Navigation.BaseUri}{(IsList ? "tasks" : "calendar")}?share={Uri.EscapeDataString(Session.MailboxAddress)}";

    protected override Task OnInitializedAsync() => TakeAsync(() => Sharing.ListAsync(CalendarId));

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && field is not null)
        {
            await field.FocusAsync();
        }
        else if (focusesHeading)
        {
            focusesHeading = false;
            await heading.FocusAsync();
        }
    }

    private static IEnumerable<(string Kind, string Level, Func<CalendarShareRequest, string, CalendarShareRequest> Change)> LevelsOf(CalendarShare share) =>
    [
        ("normal", share.Normal, (now, level) => now with { Normal = level }),
        ("private", share.Private, (now, level) => now with { Private = level }),
        ("confidential", share.Confidential, (now, level) => now with { Confidential = level })
    ];

    private string NameOf(CalendarShare share) => share.Kind == "everybody" ? Text["Share.everybody"] : share.Kind == "group" ? Text.Format("Share.group", share.Name ?? share.Person) : share.Name ?? share.Person;

    private async Task AddAsync()
    {
        if (isAdding)
        {
            return;
        }

        isAdding = true;
        await field!.CommitAsync();
        added = [];
        var (done, choice) = (new List<MailAddress>(), preset);
        foreach (var person in people)
        {
            if (!await TakeAsync(() => Sharing.ShareAsync(CalendarId, SharePresets.ForCalendar(person.Address, choice)), person.Address))
            {
                break;
            }

            done.Add(person);
        }

        (people, added, isAdding) = ([.. people.Except(done)], done, false);
    }

    private Task ChooseAsync(CalendarShare share, string? choice)
    {
        if (choice is null or SharePresets.Custom)
        {
            opened = share.Person;
            return Task.CompletedTask;
        }

        return ChangeAsync(share, _ => SharePresets.ForCalendar(share.Person, choice));
    }

    private async Task RemoveAsync(CalendarShare share)
    {
        added = [];
        await TakeAsync(() => Find(share.Person) is null ? null : Sharing.UnshareAsync(CalendarId, share.Person));
        focusesHeading = Find(share.Person) is null;
    }

    private Task<bool> ChangeAsync(CalendarShare share, Func<CalendarShareRequest, CalendarShareRequest> change) =>
        TakeAsync(() => Find(share.Person) is { } known ? Sharing.ShareAsync(CalendarId, change(known.ToRequest())) : null);

    private CalendarShare? Find(string person) => shares?.FirstOrDefault(share => share.Person == person);

    /// <summary>One change after the other, each made to what the one before has left. The controls stay usable, so nobody loses their place.</summary>
    private Task<bool> TakeAsync(Func<Task<SharingAnswer<CalendarShareList>>?> ask, string? person = null)
    {
        var taking = TakeAsync(before, ask, person);
        before = taking;
        return taking;
    }

    private async Task<bool> TakeAsync(Task last, Func<Task<SharingAnswer<CalendarShareList>>?> ask, string? person)
    {
        await last.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        try
        {
            if (ask() is not { } asking)
            {
                return true;
            }

            (isBusy, problem) = (true, null);
            StateHasChanged();
            var answer = await asking;
            shares = answer.Value?.Items ?? shares;
            problem = answer.Problem is { } code ? Text.SharingProblem(code, person) : null;
            return problem is null;
        }
        finally
        {
            isBusy = false;
        }
    }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Closed.InvokeAsync() : Task.CompletedTask;
}
