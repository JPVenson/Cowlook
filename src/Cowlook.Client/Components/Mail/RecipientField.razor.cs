using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Mail;

/// <summary>Addresses as chips, with suggestions while somebody types (specs/ui-03, section 6).</summary>
public sealed partial class RecipientField : IAsyncDisposable
{
    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(120);

    private string typed = "";
    private int highlighted;
    private IReadOnlyList<Choice> found = [];
    private CancellationTokenSource? search;
    private DotNetObjectReference<RecipientField>? reference;
    private ScriptModule? module;
    private ElementReference host, input;
    private (MailAddress Person, double Left, double Top)? menu;

    [Inject] private ISenderService Senders { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>Tells the fields of a form apart.</summary>
    [Parameter, EditorRequired] public string Name { get; set; } = "";
    [Parameter, EditorRequired] public string Label { get; set; } = "";
    [Parameter, EditorRequired] public IReadOnlyList<MailAddress> People { get; set; } = [];
    [Parameter] public EventCallback<IReadOnlyList<MailAddress>> PeopleChanged { get; set; }

    /// <summary>Whom the other fields have already.</summary>
    [Parameter] public IReadOnlyList<MailAddress> Others { get; set; } = [];
    [Parameter] public RenderFragment? ChildContent { get; set; }

    /// <summary>Somebody wants a person in another field, whose name comes with it.</summary>
    [Parameter] public EventCallback<(MailAddress Person, string Field)> Moved { get; set; }

    private bool IsFocused { get; set; }

    public async ValueTask DisposeAsync()
    {
        search?.Cancel();
        search?.Dispose();
        reference?.Dispose();
        if (module is not null)
        {
            await module.DisposeAsync();
        }
    }

    public async Task FocusAsync() => await input.FocusAsync();

    /// <summary>Takes over what is typed but not finished.</summary>
    public Task CommitAsync() => typed.Trim().Length == 0 ? Task.CompletedTask : AddAsync(RecipientParser.Parse(typed));

    /// <summary>The browser drops line breaks when it pastes into a line, and they are what separates addresses in a column.</summary>
    [JSInvokable]
    public Task PasteAsync(string text) => AddAsync(RecipientParser.Parse(typed + text));

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            module = new(Script, "./Components/Mail/RecipientField.razor.js");
            reference = DotNetObjectReference.Create(this);
            await module.RunAsync("watch", host, reference);
        }
    }

    private void OpenMenu(MailAddress person, double left, double top) => menu = (person, left, top);

    /// <summary>Fingers have no other button. Pointers get the menu there, and keys with Shift and F10.</summary>
    private void TapChip(MailAddress person, PointerEventArgs args)
    {
        if (args.PointerType == "touch")
        {
            OpenMenu(person, args.ClientX, args.ClientY);
        }
    }

    private IReadOnlyList<MenuItem> ItemsOf(MailAddress person) =>
    [
        new("compose.recipient.edit", Text["Edit"], () => EditAsync(IndexOf(person)), "compose"),
        new("compose.recipient.remove", Text["Remove"], () => RemoveAsync(IndexOf(person)), "close"),
        new("compose.recipient.copy", Text["CopyAddress"], () => module?.RunAsync("copy", person.Address) ?? Task.CompletedTask, "note"),
        .. new[] { ("to", "MoveToTo"), ("cc", "MoveToCc"), ("bcc", "MoveToBcc") }.Where(field => Moved.HasDelegate && field.Item1 != Name)
            .Select((field, index) => new MenuItem($"compose.recipient.{field.Item1}", Text[field.Item2], () => Moved.InvokeAsync((person, field.Item1)), "move", StartsGroup: index == 0))
    ];

    private int IndexOf(MailAddress person) => People.Index().First(entry => entry.Item == person).Index;

    private static string TitleOf(MailAddress person) => person.Name is null ? person.Address : $"{person.Name} <{person.Address}>";

    private async Task TypeAsync(string? text)
    {
        typed = text ?? "";
        if (typed.IndexOfAny([',', ';']) >= 0 && typed.Count(sign => sign == '"') % 2 == 0)
        {
            // The part after the last separator is still being typed.
            var end = typed.LastIndexOfAny([',', ';']);
            var (done, rest) = (typed[..end], typed[(end + 1)..]);
            await AddAsync(RecipientParser.Parse(done));
            typed = rest.TrimStart();
            return;
        }

        if (typed.EndsWith(' ') && RecipientParser.IsAddress(typed.Trim()))
        {
            await CommitAsync();
            return;
        }

        await SuggestAsync();
    }

    private async Task SuggestAsync()
    {
        search?.Cancel();
        search?.Dispose();
        search = new();
        var token = search.Token;
        var wanted = typed.Trim();
        if (wanted.Length == 0)
        {
            found = [];
            return;
        }

        await Task.Delay(TypingPause, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (token.IsCancellationRequested)
        {
            return;
        }

        var people = await Senders.FindPeopleAsync(wanted, token);
        if (!token.IsCancellationRequested)
        {
            // A list is taken as its members. Those who are there already stay as they are.
            found =
            [
                .. people.Groups.Where(group => !group.Members.All(IsPresent)).Select(group => new Choice(group.Members, group)),
                .. people.Items.Where(person => !IsPresent(person)).Take(6).Select(person => new Choice([person]))
            ];

            // Somebody who types a whole address means exactly that one.
            highlighted = RecipientParser.IsAddress(wanted) && found.All(choice => !choice.People[0].Address.Equals(wanted, StringComparison.OrdinalIgnoreCase)) ? -1 : 0;
        }
    }

    private bool IsPresent(MailAddress person) => People.Concat(Others).Any(other => other.Address.Equals(person.Address, StringComparison.OrdinalIgnoreCase));

    private async Task HandleKeyAsync(KeyboardEventArgs args)
    {
        switch (args.Key)
        {
            case "ArrowDown" when found.Count > 0:
                highlighted = (highlighted + 1) % found.Count;
                break;
            case "ArrowUp" when found.Count > 0:
                highlighted = highlighted <= 0 ? found.Count - 1 : highlighted - 1;
                break;
            case "Enter" or "Tab" when found.Count > 0 && highlighted >= 0:
                await TakeAsync(found[highlighted]);
                break;
            case "Enter" when !args.CtrlKey && !args.MetaKey:
                await CommitAsync();
                break;
            case "Escape":
                found = [];
                break;
            case "Backspace" when typed.Length == 0 && People.Count > 0:
                await RemoveAsync(People.Count - 1);
                break;
        }
    }

    private Task TakeAsync(Choice choice) => AddAsync(choice.People);

    private async Task AddAsync(IReadOnlyList<MailAddress> people)
    {
        search?.Cancel();
        (typed, found) = ("", []);
        var added = people.Where(person => !IsPresent(person)).DistinctBy(person => person.Address, StringComparer.OrdinalIgnoreCase).ToArray();
        if (added.Length > 0)
        {
            await PeopleChanged.InvokeAsync([.. People, .. added]);
        }
    }

    private async Task RemoveAsync(int index)
    {
        await PeopleChanged.InvokeAsync([.. People.Where((_, other) => other != index)]);
        await input.FocusAsync();
    }

    private async Task EditAsync(int index)
    {
        var person = People[index];
        await CommitAsync();
        await PeopleChanged.InvokeAsync([.. People.Where(other => other != person)]);
        typed = TitleOf(person);
        await input.FocusAsync();
    }

    private Task HandleChipKeyAsync(KeyboardEventArgs args, int index) => args.Key switch
    {
        "Delete" or "Backspace" => RemoveAsync(index),
        "Enter" or "F2" => EditAsync(index),
        _ => Task.CompletedTask
    };

    private async Task ForgetAsync(Choice choice)
    {
        found = [.. found.Where(other => other != choice)];
        await Senders.ForgetPersonAsync(choice.People[0].Address);
    }

    private Task LeaveAsync()
    {
        IsFocused = false;
        return CommitAsync();
    }

    /// <param name="People">Whom the choice adds.</param>
    /// <param name="Group">The distribution list, or null for one person.</param>
    private sealed record Choice(IReadOnlyList<MailAddress> People, PeopleGroup? Group = null);
}
