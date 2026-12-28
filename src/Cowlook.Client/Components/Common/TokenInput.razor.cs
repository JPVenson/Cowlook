using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Common;

/// <summary>Several addresses or phrases in one field. Enter, or leaving the field, adds what was typed.</summary>
public sealed partial class TokenInput
{
    private static readonly char[] Separators = [';', ',', ' ', '\n', '\t'];

    private readonly string fallbackId = $"cl-tokens-{Guid.NewGuid():N}";
    private ElementReference input;
    private string typed = "";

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

    private Task TypeAsync(ChangeEventArgs args)
    {
        typed = args.Value as string ?? "";
        return IsAddress && (typed.EndsWith(',') || typed.EndsWith(';')) ? CommitAsync() : Task.CompletedTask;
    }

    private async Task HandleKeyAsync(KeyboardEventArgs args)
    {
        if (args.Key == "Enter")
        {
            await CommitAsync();
        }
        else if (args.Key == "Backspace" && typed.Length == 0 && Values.Count > 0)
        {
            await RemoveAsync(Values[^1]);
        }
    }

    private async Task CommitAsync()
    {
        var added = IsAddress ? typed.Split(Separators, StringSplitOptions.RemoveEmptyEntries) : string.IsNullOrWhiteSpace(typed) ? [] : [typed.Trim()];
        typed = "";
        if (added.Length > 0)
        {
            await Changed.InvokeAsync([.. Values.Concat(added.Select(text => text.Trim())).Distinct(StringComparer.Ordinal)]);
        }
    }

    private Task RemoveAsync(string value) => Changed.InvokeAsync([.. Values.Where(other => other != value)]);
}
