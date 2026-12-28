using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Common;

/// <summary>Asks for one of several choices, or only for a yes if there is just one.</summary>
public sealed partial class ChoiceDialog
{
    private string? selected;
    private ElementReference confirm;

    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public string Title { get; set; } = "";
    [Parameter] public string? Message { get; set; }

    /// <summary>The first one that is possible is chosen at the beginning.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<DialogChoice> Choices { get; set; } = [];
    [Parameter, EditorRequired] public string ConfirmLabel { get; set; } = "";
    [Parameter] public string? CancelLabel { get; set; }

    /// <summary>The value of the choice, or null if somebody changed their mind.</summary>
    [Parameter] public EventCallback<string?> Answered { get; set; }

    protected override void OnInitialized() => selected = Choices.FirstOrDefault(choice => !choice.IsDisabled)?.Value;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await confirm.FocusAsync();
        }
    }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Answered.InvokeAsync(null) : Task.CompletedTask;
}
