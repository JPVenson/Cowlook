using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Shell;

/// <summary>The keys, wherever somebody is when they ask.</summary>
public sealed partial class ShortcutHelp
{
    private ElementReference closeButton;

    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Closed { get; set; }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await closeButton.FocusAsync();
        }
    }
}
