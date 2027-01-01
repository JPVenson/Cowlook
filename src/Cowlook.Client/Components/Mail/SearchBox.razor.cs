using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Mail;

/// <summary>The search field with what was searched for before, people, and conditions people may not know.</summary>
/// <remarks>It fills its part of the head itself, for the reason given at <see cref="Common.SearchField"/>.</remarks>
public sealed partial class SearchBox : IDisposable
{
    private static readonly TimeSpan SuggestionPause = TimeSpan.FromMilliseconds(180);

    private static readonly (string English, string German, string Label)[] Conditions =
        [("has:attachment", "hat:anhang", "FilterAttachments"), ("is:unread", "ist:ungelesen", "Unread"), ("is:flagged", "ist:gekennzeichnet", "Flagged"),
            ("after:7d", "nach:7t", "SearchLastWeek")];

    private IReadOnlyList<MailAddress> people = [];
    private bool isOpen, showsForm;
    private int highlighted = -1;
    private int number;
    private SearchDraft draft = default!;
    private ElementReference input;

    [Inject] private TimeProvider Clock { get; set; } = default!;
    [Inject] private ISearchHistory History { get; set; } = default!;
    [Inject] private ISenderService Senders { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>What the page searches for. That is not always what stands in the field.</summary>
    [Parameter] public string Value { get; set; } = "";

    /// <summary>When somebody pauses or presses Enter, and not with every letter.</summary>
    [Parameter] public EventCallback<string> ValueChanged { get; set; }

    /// <summary>With every letter. It is no callback of Blazor, because those draw the whole page.</summary>
    [Parameter] public Action? Typed { get; set; }

    private bool IsShown => isOpen && !showsForm && Choices.Count > 0;

    private IReadOnlyList<Choice> Choices => draft.Text.Length == 0
        ? [.. History.Items.Select(item => new Choice("clock", item, null, item)), .. Conditions.Select(entry => new Choice("filter", Text[entry.Label], Text.IsGerman ? entry.German : entry.English, Text.IsGerman ? entry.German : entry.English))]
        : [.. people.Select(person => new Choice("person", person.Name ?? person.Address, person.Name is null ? null : person.Address, $"{(Text.IsGerman ? "von" : "from")}:{person.Address}"))];

    public ValueTask FocusAsync() => input.FocusAsync();

    public void Dispose()
    {
        number++;
        draft.Drop();
    }

    protected override void OnInitialized() => draft = new(Clock);

    protected override void OnParametersSet() => draft.Follow(Value);

    private Task TypeAsync(string? text)
    {
        (highlighted, isOpen) = (-1, true);
        Typed?.Invoke();
        return Task.WhenAll(SearchSoonAsync(text ?? ""), SuggestAsync(text ?? ""));
    }

    private async Task SearchSoonAsync(string text)
    {
        if (await draft.TypeAsync(text))
        {
            await ValueChanged.InvokeAsync(draft.Text);
        }
    }

    private async Task SuggestAsync(string text)
    {
        var turn = ++number;
        await Task.Delay(SuggestionPause, Clock);
        if (turn != number)
        {
            return;
        }

        // Only a single word can be a person. A condition is one already.
        IReadOnlyList<MailAddress> found = text.Trim() is { Length: > 1 } word && !word.Contains(':', StringComparison.Ordinal) ? [.. (await Senders.FindPeopleAsync(word, CancellationToken.None)).Items.Take(4)] : [];
        people = turn == number ? found : people;
    }

    /// <summary>Without waiting, because nobody types on.</summary>
    private Task SearchAsync(string search)
    {
        (showsForm, isOpen, highlighted, people) = (false, false, -1, []);
        number++;
        History.Add(search);
        return draft.HandOver(search) ? ValueChanged.InvokeAsync(search) : Task.CompletedTask;
    }

    private async Task HandleKeyAsync(KeyboardEventArgs args)
    {
        switch (args.Key)
        {
            case "ArrowDown" when IsShown:
                highlighted = (highlighted + 1) % Choices.Count;
                break;
            case "ArrowUp" when IsShown:
                highlighted = highlighted <= 0 ? Choices.Count - 1 : highlighted - 1;
                break;
            case "Enter" when IsShown && highlighted >= 0:
                await SearchAsync(Choices[highlighted].Search);
                break;
            case "Enter":
                await SearchAsync(draft.Text);
                break;
            case "Escape" when IsShown:
                isOpen = false;
                break;
            case "Escape":
                // The browser empties the field as well, and the suggestions for an empty one would open with it.
                await SearchAsync("");
                break;
        }
    }

    private async Task CloseSoonAsync()
    {
        // The click on a suggestion comes after the field has lost the focus.
        await Task.Delay(150);
        isOpen = false;
        History.Add(draft.Text);
    }

    /// <param name="Search">What stands in the field afterwards.</param>
    private sealed record Choice(string Icon, string Label, string? Hint, string Search);
}
