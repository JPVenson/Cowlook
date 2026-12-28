using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Todo;

/// <summary>Flagged messages in the place of the tasks. A tick removes the flag, and the title opens the message in mail.</summary>
public sealed partial class FlaggedMail : IDisposable
{
    private ElementReference title;

    [Inject] private IFlaggedMailService Flagged { get; set; } = default!;
    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IReadingService Reading { get; set; } = default!;
    [Inject] private IComposeService Compose { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>Before the title, for a button that opens the lists on a small screen.</summary>
    [Parameter] public RenderFragment? LeadingContent { get; set; }

    public ValueTask FocusTitleAsync() => title.FocusAsync();

    public void Dispose() => Flagged.Changed -= Refresh;

    protected override void OnInitialized() => Flagged.Changed += Refresh;

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private async Task OpenAsync(MessageSummary message)
    {
        // Open before the page changes, because on a phone the mail page looks once whether it begins with a message.
        await Compose.ParkAsync();
        var opening = Reading.OpenAsync(new(message.Id, message));
        Navigation.NavigateTo("mail");
        await opening;
    }
}
