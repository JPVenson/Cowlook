using Cowlook.Client.Components.Mail;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Settings;

public sealed partial class NotificationSettingsPage : IAsyncDisposable
{
    private ScriptModule? module;
    private bool isRefused, isBusy;
    private bool showsDetails = true;

    /// <summary>One of <see cref="NoticeTargetStates"/>, or null until the server has answered.</summary>
    private string? state;
    private string browser = "ready";
    private string? result;

    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private ISessionService Session { get; set; } = default!;
    [Inject] private INoticeService Notices { get; set; } = default!;
    [Inject] private BrowserNotices Browser { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    private bool IsOn => state == NoticeTargetStates.On;

    private bool CanAgree => state != NoticeTargetStates.SharedComputer && browser == "ready";

    private string? Note => state == NoticeTargetStates.SharedComputer ? "Notices.shared"
        : browser switch { "refused" => "NotificationsRefused", "homeScreen" => "Notices.homeScreen", "unsupported" => "Notices.unsupported", _ => result };

    public ValueTask DisposeAsync() => module?.DisposeAsync() ?? ValueTask.CompletedTask;

    protected override async Task OnInitializedAsync()
    {
        browser = await Browser.DescribeAsync();
        await Notices.LoadAsync();
        (state, showsDetails) = (Notices.Current?.State, Notices.Current?.ShowsDetails ?? true);
    }

    /// <summary>The browser asks the person itself, once, and only after a click like this one.</summary>
    private async Task ToggleAsync(ChangeEventArgs args)
    {
        var isWanted = args.Value is true;
        module ??= new(Script, "./Components/Shell/Shell.razor.js");
        isRefused = isWanted && await module.GetAsync("askPermission", "unsupported") != "granted";
        await Settings.SetDesktopNotificationsAsync(isWanted && !isRefused);
    }

    /// <summary>Played once, so that nobody has to wait for a message to know it.</summary>
    private async Task ToggleSoundAsync(ChangeEventArgs args)
    {
        await Settings.SetGeneralAsync(new(NoticeSound: args.Value is true));
        if (args.Value is true)
        {
            await using var sound = new ScriptModule(Script, MailNotices.ScriptPath);
            await sound.RunAsync("play");
        }
    }

    private async Task ToggleNoticesAsync(ChangeEventArgs args)
    {
        (isBusy, result) = (true, null);
        if (args.Value is true)
        {
            var isDone = await Browser.StartAsync(Session.PersonId!.Value, Text.Language, showsDetails);
            browser = await Browser.DescribeAsync();
            result = isDone ? null : "Notices.failed";
        }
        else
        {
            await Browser.StopAsync();
        }

        (state, isBusy) = (Notices.Current?.State ?? state, false);
    }

    private async Task ToggleDetailsAsync(ChangeEventArgs args)
    {
        showsDetails = args.Value is true;
        if (IsOn)
        {
            isBusy = true;
            await Browser.StartAsync(Session.PersonId!.Value, Text.Language, showsDetails);
            isBusy = false;
        }
    }

    private async Task TryAsync()
    {
        isBusy = true;
        result = await Notices.TryAsync() ? "Notices.sent" : "Notices.notSent";
        isBusy = false;
    }
}
