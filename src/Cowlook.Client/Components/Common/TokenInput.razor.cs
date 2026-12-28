using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Common;

/// <summary>
/// Several addresses or phrases in one field. Enter, or leaving the field, adds what was typed. For addresses it suggests the same people as the
/// fields of a message.
/// </summary>
public sealed partial class TokenInput : IDisposable
{
    private static readonly char[] Separators = [';', ',', ' ', '\n', '\t'];

    private readonly string fallbackId = $"cl-tokens-{Guid.NewGuid():N}";
    private ElementReference input;
    private string typed = "";
    private PeopleSuggestions suggestions = default!;

    [Inject] private ISenderService Senders { get; set; } = default!;

    [CascadingParameter] private MailText Text { get; set; } = default!;

    [Parameter, EditorRequired] public IReadOnlyList<string> Values { get; set; } = [];

    [Parameter, EditorRequired] public string Label { get; set; } = "";

    /// <summary>Whether these are mail addresses, which a separator ends as well.</summary>
    [Parameter] public bool IsAddress { get; set; }

    [Parameter] public string? Error { get; set; }

    [Parameter] public bool Disabled { get; set; }

    [Parameter] public EventCallback<IReadOnlyList<string>> Changed { get; set; }

    [Parameter] public string? InputId { get; set; }

    private string Id => InputId ?? fallbackId;

    private string ErrorId => $"{Id}-error";

    public ValueTask FocusAsync() => input.FocusAsync();

    public void Dispose() => suggestions.Dispose();

    protected override void OnInitialized() => suggestions = new(Senders);

    private Task TypeAsync(ChangeEventArgs args)
    {
        typed = args.Value as string ?? "";
        return !IsAddress ? Task.CompletedTask : typed.EndsWith(',') || typed.EndsWith(';') ? CommitAsync() : suggestions.FindAsync(typed, IsPresent);
    }

    private bool IsPresent(MailAddress person) => Values.Contains(person.Address, StringComparer.OrdinalIgnoreCase);

    private async Task HandleKeyAsync(KeyboardEventArgs args)
    {
        if (suggestions.Move(args.Key))
        {
            return;
        }

        if (args.Key is "Enter" or "Tab" && suggestions.Chosen is { } choice)
        {
            await AddAsync(choice.People.Select(person => person.Address));
        }
        else if (args.Key == "Escape")
        {
            suggestions.Clear();
        }
        else if (args.Key == "Enter")
        {
            await CommitAsync();
        }
        else if (args.Key == "Backspace" && typed.Length == 0 && Values.Count > 0)
        {
            await RemoveAsync(Values[^1]);
        }
    }

    private Task CommitAsync() => AddAsync(IsAddress ? typed.Split(Separators, StringSplitOptions.RemoveEmptyEntries) : string.IsNullOrWhiteSpace(typed) ? [] : [typed.Trim()]);

    private async Task AddAsync(IEnumerable<string> added)
    {
        typed = "";
        suggestions.Clear();
        var values = Values.Concat(added).Distinct(StringComparer.Ordinal).ToArray();
        if (values.Length != Values.Count)
        {
            await Changed.InvokeAsync(values);
        }
    }

    private Task RemoveAsync(string value) => Changed.InvokeAsync([.. Values.Where(other => other != value)]);
}
