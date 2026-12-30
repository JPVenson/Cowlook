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
    private string typed = "";
    private PeopleSuggestions suggestions = default!;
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

    /// <summary>Somebody wants to pick people out of the address books. Without a handler the label is only a label.</summary>
    [Parameter] public EventCallback PeopleWanted { get; set; }

    /// <summary>Somebody wants a person in another field, whose name comes with it.</summary>
    [Parameter] public EventCallback<(MailAddress Person, string Field)> Moved { get; set; }

    private bool IsFocused { get; set; }

    public async ValueTask DisposeAsync()
    {
        suggestions.Dispose();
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

    protected override void OnInitialized() => suggestions = new(Senders);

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

        await suggestions.FindAsync(typed, IsPresent);
    }

    private bool IsPresent(MailAddress person) => People.Concat(Others).Any(other => other.Address.Equals(person.Address, StringComparison.OrdinalIgnoreCase));

    private async Task HandleKeyAsync(KeyboardEventArgs args)
    {
        switch (args.Key)
        {
            case not null when suggestions.Move(args.Key):
                break;
            case "Enter" or "Tab" when suggestions.Chosen is { } choice:
                await AddAsync(choice.People);
                break;
            case "Enter" when !args.CtrlKey && !args.MetaKey:
                await CommitAsync();
                break;
            case "Escape":
                suggestions.Clear();
                break;
            case "Backspace" when typed.Length == 0 && People.Count > 0:
                await RemoveAsync(People.Count - 1);
                break;
        }
    }


    private async Task AddAsync(IReadOnlyList<MailAddress> people)
    {
        suggestions.Clear();
        typed = "";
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


    private Task LeaveAsync()
    {
        IsFocused = false;
        return CommitAsync();
    }
}
