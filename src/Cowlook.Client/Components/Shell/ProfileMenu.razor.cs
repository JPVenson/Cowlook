using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Shell;

/// <summary>Who is signed in, and the way out.</summary>
public sealed partial class ProfileMenu
{
    private bool isOpen;

    [Inject] private ISessionService Session { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;
    [Parameter] public EventCallback SettingsWanted { get; set; }
    [Parameter] public EventCallback HelpWanted { get; set; }

    [Parameter] public EventCallback GuideWanted { get; set; }

    private Task RunAsync(EventCallback command)
    {
        isOpen = false;
        return command.InvokeAsync();
    }

    private Task SignOutAsync()
    {
        isOpen = false;
        return Shell.SignOutAsync();
    }

    private async Task ToggleThemeAsync()
    {
        isOpen = false;
        await Settings.SetThemeAsync(Settings.Theme == "dark" ? "light" : "dark");
    }
}
