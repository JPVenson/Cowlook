using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Mail;

/// <summary>A colour for the picture of a folder, so that it is found sooner among many.</summary>
public sealed partial class FolderColourDialog
{
    private ElementReference host;

    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public string Folder { get; set; } = "";

    /// <summary>The name of its colour, or null.</summary>
    [Parameter] public string? Selected { get; set; }

    /// <summary>With the name of the colour, or null for none.</summary>
    [Parameter] public EventCallback<string?> Chosen { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    private string Title => Text.Format("FolderColour.title", Folder);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await host.FocusAsync();
        }
    }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Closed.InvokeAsync() : Task.CompletedTask;
}
