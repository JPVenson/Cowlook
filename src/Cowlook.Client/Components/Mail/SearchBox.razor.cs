using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Mail;

/// <summary>The search field with what was searched for before, people, and conditions people may not know.</summary>
/// <remarks>It fills its part of the head itself, for the reason given at <see cref="Common.SearchField"/>.</remarks>
public sealed partial class SearchBox
{
    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(180);

    private static readonly (string English, string German, string Label)[] Conditions =
        [("has:attachment", "hat:anhang", "FilterAttachments"), ("is:unread", "ist:ungelesen", "Unread"), ("is:flagged", "ist:gekennzeichnet", "Flagged"),
            ("after:7d", "nach:7t", "SearchLastWeek")];

    private IReadOnlyList<MailAddress> people = [];
    private bool isOpen, showsForm;
    private int highlighted = -1;
    private int number;
    private ElementReference input;

    [Inject] private ISearchHistory History { get; set; } = default!;
    [Inject] private ISenderService Senders { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public string Value { get; set; } = "";
    [Parameter] public EventCallback<string> ValueChanged { get; set; }

    private bool IsShown => isOpen && !showsForm && Choices.Count > 0;

    private IReadOnlyList<Choice> Choices => Value.Length == 0
        ? [.. History.Items.Select(item => new Choice("clock", item, null, item)), .. Conditions.Select(entry => new Choice("filter", Text[entry.Label], Text.IsGerman ? entry.German : entry.English, Text.IsGerman ? entry.German : entry.English))]
        : [.. people.Select(person => new Choice("person", person.Name ?? person.Address, person.Name is null ? null : person.Address, $"{(Text.IsGerman ? "von" : "from")}:{person.Address}"))];

    public ValueTask FocusAsync() => input.FocusAsync();

    private async Task TypeAsync(ChangeEventArgs args)
    {
        var text = args.Value as string ?? "";
        (highlighted, isOpen) = (-1, true);
        var turn = ++number;
        await ValueChanged.InvokeAsync(text);
        await Task.Delay(TypingPause);
        if (turn != number)
        {
            return;
        }

        // Only a single word can be a person. A condition is one already.
        people = text.Trim() is { Length: > 1 } word && !word.Contains(':', StringComparison.Ordinal) ? [.. (await Senders.FindPeopleAsync(word, CancellationToken.None)).Items.Take(4)] : [];
    }

    private async Task SearchAsync(string search)
    {
        (showsForm, isOpen, people) = (false, false, []);
        number++;
        History.Add(search);
        await ValueChanged.InvokeAsync(search);
    }

    private async Task TakeAsync(Choice choice)
    {
        (isOpen, highlighted, people) = (false, -1, []);
        number++;
        History.Add(choice.Search);
        await ValueChanged.InvokeAsync(choice.Search);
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
                await TakeAsync(Choices[highlighted]);
                break;
            case "Enter":
                isOpen = false;
                History.Add(Value);
                break;
            case "Escape" when IsShown:
                isOpen = false;
                break;
            case "Escape":
                // What was typed last may not have arrived yet, and the suggestions for an empty field would open with it.
                isOpen = false;
                await ValueChanged.InvokeAsync("");
                break;
        }
    }

    private async Task CloseSoonAsync()
    {
        // The click on a suggestion comes after the field has lost the focus.
        await Task.Delay(150);
        isOpen = false;
        History.Add(Value);
    }

    /// <param name="Search">What stands in the field afterwards.</param>
    private sealed record Choice(string Icon, string Label, string? Hint, string Search);
}
