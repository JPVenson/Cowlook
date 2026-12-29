using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Common;

/// <summary>Asks for one line of text, or only for a yes.</summary>
public sealed partial class TextDialog
{
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public string Title { get; set; } = "";
    [Parameter] public string? Message { get; set; }
    [Parameter, EditorRequired] public string ConfirmLabel { get; set; } = "";
    [Parameter] public bool HasInput { get; set; }
    /// <summary>Nobody reads along, and spaces at the ends belong to it.</summary>
    [Parameter] public bool IsSecret { get; set; }

    /// <summary>What was wrong with the last answer.</summary>
    [Parameter] public string? Error { get; set; }
    [Parameter] public int MaxLength { get; set; } = 100;
    [Parameter] public string Value { get; set; } = "";
    [Parameter] public EventCallback<string> Confirmed { get; set; }
    [Parameter] public EventCallback Cancelled { get; set; }

    private string value = "";
    private ElementReference input, confirm;

    protected override void OnInitialized() => value = Value;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await (HasInput ? input : confirm).FocusAsync();
        }
    }

    private Task ConfirmAsync()
    {
        var answer = IsSecret ? value : value.Trim();
        value = IsSecret ? "" : value;
        return Confirmed.InvokeAsync(answer);
    }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key switch
    {
        "Escape" => Cancelled.InvokeAsync(),
        "Enter" when HasInput && !string.IsNullOrWhiteSpace(value) => ConfirmAsync(),
        _ => Task.CompletedTask
    };
}
