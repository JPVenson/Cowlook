using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Mail;

/// <summary>An attached text file. It is shown as the text it is, whatever is in it.</summary>
public sealed partial class TextViewer
{
    [Inject] private IReadingService Reading { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public Guid MessageId { get; set; }
    [Parameter, EditorRequired] public AttachmentSummary File { get; set; } = default!;

    /// <summary>For the download.</summary>
    [Parameter, EditorRequired] public string Address { get; set; } = "";
    [Parameter] public EventCallback Closed { get; set; }

    private AttachmentText? content;
    private bool hasFailed;
    private ElementReference close;

    protected override async Task OnInitializedAsync()
    {
        content = await Reading.GetAttachmentTextAsync(MessageId, File.PartId);
        hasFailed = content is null;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await close.FocusAsync();
        }
    }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Closed.InvokeAsync() : Task.CompletedTask;
}
