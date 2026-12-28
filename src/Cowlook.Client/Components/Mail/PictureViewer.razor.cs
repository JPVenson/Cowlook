using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Mail;

/// <summary>The pictures of a message, one at a time and as large as the window allows.</summary>
public sealed partial class PictureViewer
{
    private AttachmentSummary? shown;
    private ElementReference host;

    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public IReadOnlyList<AttachmentSummary> Pictures { get; set; } = [];
    [Parameter, EditorRequired] public AttachmentSummary Current { get; set; } = default!;
    [Parameter, EditorRequired] public Func<AttachmentSummary, string> AddressOf { get; set; } = default!;
    [Parameter] public EventCallback Closed { get; set; }

    private AttachmentSummary Shown => shown ?? Current;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await host.FocusAsync();
        }
    }

    private void Move(int offset)
    {
        var index = Pictures.Select((picture, position) => (picture, position)).First(entry => entry.picture.PartId == Shown.PartId).position;
        shown = Pictures[(index + offset + Pictures.Count) % Pictures.Count];
    }

    private Task HandleKeyAsync(KeyboardEventArgs args)
    {
        switch (args.Key)
        {
            case "Escape":
                return Closed.InvokeAsync();
            case "ArrowLeft":
                Move(-1);
                break;
            case "ArrowRight":
                Move(1);
                break;
        }

        return Task.CompletedTask;
    }
}
