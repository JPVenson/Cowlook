using Cowlook.Client.Components.Mail;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Sharing;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Sharing;

/// <summary>Who else may use a mail folder, or the whole mailbox. Every change is made at once, as SOGo does it (specs/ui-02, section 7.8).</summary>
public sealed partial class FolderShareDialog
{
    private IReadOnlyList<FolderShare>? shares;
    private IReadOnlyList<MailAddress> people = [], added = [];
    private string scope = "folder", preset = SharePresets.Reader;
    private string? problem, opened;
    private Task before = Task.CompletedTask;
    private bool isBusy, isAdding, focusesHeading;
    private RecipientField? field;
    private ElementReference heading;

    [Inject] private ISharingService Sharing { get; set; } = default!;
    [Inject] private ISessionService Session { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public FolderSummary Folder { get; set; } = default!;

    /// <summary>Whether there are folders below it.</summary>
    [Parameter] public bool HasChildren { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    private string Title => Text.Format("Share.title", Text.FolderName(Folder));

    private IReadOnlyList<string> Scopes => HasChildren ? ["folder", "below", "mailbox"] : ["folder", "mailbox"];

    protected override Task OnInitializedAsync() => TakeAsync(() => Sharing.ListAsync(Folder));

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

    private string NameOf(FolderShare share) => share.Kind == "everybody" ? Text["Share.everybody"] : share.Kind == "group" ? Text.Format("Share.group", share.Person[(share.Person.IndexOf('=', StringComparison.Ordinal) + 1)..]) : share.Person;

    private async Task AddAsync()
    {
        if (isAdding)
        {
            return;
        }

        isAdding = true;
        await field!.CommitAsync();
        added = [];
        var (done, place, rights) = (new List<MailAddress>(), scope, SharePresets.ForFolder(preset));
        foreach (var person in people)
        {
            if (!await TakeAsync(() => Sharing.ShareAsync(Folder, person.Address, rights, place), person.Address))
            {
                break;
            }

            done.Add(person);
        }

        (people, added, isAdding) = ([.. people.Except(done)], done, false);
    }

    private Task ChooseAsync(FolderShare share, string? choice)
    {
        if (choice is null or SharePresets.Custom)
        {
            opened = share.Person;
            return Task.CompletedTask;
        }

        return ChangeAsync(share, _ => SharePresets.ForFolder(choice));
    }

    private Task ToggleAsync(FolderShare share, string right, bool isOn) =>
        ChangeAsync(share, now => [.. FolderRightNames.All.Where(name => name == right ? isOn : now.Contains(name))]);

    private Task RemoveAsync(FolderShare share)
    {
        added = [];
        return ChangeAsync(share, _ => []);
    }

    /// <summary>Whoever is left without any right is taken off the list.</summary>
    private async Task ChangeAsync(FolderShare share, Func<IReadOnlyList<string>, IReadOnlyList<string>> change)
    {
        var place = scope;
        await TakeAsync(() => Find(share.Person) is not { } known ? null
            : change(known.Rights) is { Count: > 0 } rights ? Sharing.ShareAsync(Folder, known.Person, rights, place)
            : Sharing.UnshareAsync(Folder, known.Person, place));
        focusesHeading = Find(share.Person) is null;
    }

    private FolderShare? Find(string person) => shares?.FirstOrDefault(share => share.Person == person);

    /// <summary>One change after the other, each made to what the one before has left. The controls stay usable, so nobody loses their place.</summary>
    private Task<bool> TakeAsync(Func<Task<SharingAnswer<FolderShareList>>?> ask, string? person = null)
    {
        var taking = TakeAsync(before, ask, person);
        before = taking;
        return taking;
    }

    private async Task<bool> TakeAsync(Task last, Func<Task<SharingAnswer<FolderShareList>>?> ask, string? person)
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
