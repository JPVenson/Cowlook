using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Settings;

public sealed partial class NotificationSettingsPage : IAsyncDisposable
{
    private ScriptModule? module;
    private bool isRefused;

    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    public ValueTask DisposeAsync() => module?.DisposeAsync() ?? ValueTask.CompletedTask;

    /// <summary>The browser asks the person itself, once, and only after a click like this one.</summary>
    private async Task ToggleAsync(ChangeEventArgs args)
    {
        var isWanted = args.Value is true;
        module ??= new(Script, "./Components/Shell/Shell.razor.js");
        isRefused = isWanted && await module.GetAsync("askPermission", "unsupported") != "granted";
        await Settings.SetDesktopNotificationsAsync(isWanted && !isRefused);
    }
}
