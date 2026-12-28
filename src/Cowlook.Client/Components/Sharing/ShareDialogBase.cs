using Cowlook.Client.Components.Mail;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Sharing;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Sharing;

/// <summary>
/// What the dialogs that share something have in common: the people to add, the list of those who have access, and changes that run one after
/// another, each made to what the one before has left. The controls stay usable meanwhile, so nobody loses their place.
/// </summary>
/// <typeparam name="TShare">What one person may do.</typeparam>
public abstract class ShareDialogBase<TShare> : ComponentBase
    where TShare : class
{
    private Task before = Task.CompletedTask;
    private bool isAdding, focusesHeading;

    [Inject] protected ISharingService Sharing { get; set; } = default!;
    [Inject] protected ISessionService Session { get; set; } = default!;
    [CascadingParameter] private protected MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Closed { get; set; }

    /// <summary>Null until it was read.</summary>
    protected IReadOnlyList<TShare>? Shares { get; private set; }

    /// <summary>Typed, but not shared with yet.</summary>
    protected IReadOnlyList<MailAddress> People { get; set; } = [];

    /// <summary>With whom something was shared just now.</summary>
    protected IReadOnlyList<MailAddress> Added { get; private set; } = [];
    protected string? Problem { get; private set; }

    /// <summary>The person whose single rights are shown.</summary>
    protected string? Opened { get; set; }
    protected bool IsBusy { get; private set; }
    protected RecipientField? Field { get; set; }

    /// <summary>Takes the focus when the line that had it is gone.</summary>
    protected ElementReference Heading { get; set; }

    protected override Task OnInitializedAsync() => TakeAsync(ReadAsync);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && Field is not null)
        {
            await Field.FocusAsync();
        }
        else if (focusesHeading)
        {
            focusesHeading = false;
            await Heading.FocusAsync();
        }
    }

    protected abstract string PersonOf(TShare share);

    protected abstract Task<SharingAnswer<IReadOnlyList<TShare>>> ReadAsync();

    protected TShare? Find(TShare share) => Shares?.FirstOrDefault(other => PersonOf(other) == PersonOf(share));

    protected void Toggle(TShare share) => Opened = Opened == PersonOf(share) ? null : PersonOf(share);

    /// <param name="share">Shares it with one person, with what was chosen when the button was pressed.</param>
    protected async Task AddAsync(Func<string, Task<SharingAnswer<IReadOnlyList<TShare>>>> share)
    {
        if (isAdding)
        {
            return;
        }

        isAdding = true;
        await Field!.CommitAsync();
        Added = [];
        var done = new List<MailAddress>();
        foreach (var person in People)
        {
            if (!await TakeAsync(() => share(person.Address), person.Address))
            {
                break;
            }

            done.Add(person);
        }

        (People, Added, isAdding) = ([.. People.Except(done)], done, false);
    }

    /// <param name="change">Gets what the person may do now, and does nothing if they are not in the list any more.</param>
    protected async Task ChangeAsync(TShare share, Func<TShare, Task<SharingAnswer<IReadOnlyList<TShare>>>> change)
    {
        await TakeAsync(() => Find(share) is { } known ? change(known) : null);
        focusesHeading = Find(share) is null;
    }

    protected Task RemoveAsync(TShare share, Func<string, Task<SharingAnswer<IReadOnlyList<TShare>>>> unshare)
    {
        Added = [];
        return ChangeAsync(share, known => unshare(PersonOf(known)));
    }

    protected Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Closed.InvokeAsync() : Task.CompletedTask;

    protected static async Task<SharingAnswer<IReadOnlyList<TShare>>> ItemsOf<TList>(Task<SharingAnswer<TList>> asking, Func<TList, IReadOnlyList<TShare>> items)
        where TList : class => await asking is var answer && answer.Value is { } list ? new(items(list)) : new(null, answer.Problem);

    private Task<bool> TakeAsync(Func<Task<SharingAnswer<IReadOnlyList<TShare>>>?> ask, string? person = null)
    {
        var taking = TakeAsync(before, ask, person);
        before = taking;
        return taking;
    }

    private async Task<bool> TakeAsync(Task last, Func<Task<SharingAnswer<IReadOnlyList<TShare>>>?> ask, string? person)
    {
        await last.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        try
        {
            if (ask() is not { } asking)
            {
                return true;
            }

            (IsBusy, Problem) = (true, null);
            StateHasChanged();
            var answer = await asking;
            Shares = answer.Value ?? Shares;
            Problem = answer.Problem is { } code ? Text.SharingProblem(code, person) : null;
            return Problem is null;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
