using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Sharing;

/// <summary>Says with whom something is shared now, and offers to write to them. Servers tell nobody by themselves.</summary>
public sealed partial class ShareNotice
{
    [Inject] private IComposeService Compose { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public IReadOnlyList<MailAddress> People { get; set; } = [];
    [Parameter, EditorRequired] public string Subject { get; set; } = "";
    [Parameter, EditorRequired] public string Message { get; set; } = "";

    /// <summary>The form is about to open on the mail page.</summary>
    [Parameter] public EventCallback Leaving { get; set; }

    private async Task WriteAsync()
    {
        await Leaving.InvokeAsync();
        Navigation.NavigateTo("mail");
        await Compose.ParkAsync();
        await Compose.OpenAsync(new DraftSeed("new", To: People, Subject: Subject, Text: Message));
    }
}
