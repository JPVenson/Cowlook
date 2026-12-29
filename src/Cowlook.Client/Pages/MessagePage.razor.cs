using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Pages;

/// <summary>One message by its address: in a window of its own, or from a link, for example of a task.</summary>
public sealed partial class MessagePage : IDisposable
{
    private MessageSummary? message;
    private bool isGone;

    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IReadingService Reading { get; set; } = default!;
    [Inject] private IComposeService Compose { get; set; } = default!;
    [Inject] private IFilterService Filters { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;
    [Parameter] public Guid Id { get; set; }

    public void Dispose()
    {
        Reading.Changed -= Refresh;
        Compose.Changed -= Refresh;
        Mail.Changed -= Follow;
    }

    protected override void OnInitialized()
    {
        Reading.Changed += Refresh;
        Compose.Changed += Refresh;
        Mail.Changed += Follow;
    }

    protected override async Task OnParametersSetAsync()
    {
        await LoadAsync();
        if (message is { IsUnread: true })
        {
            await Mail.ApplyToMessagesAsync([message], new("setRead", true));
        }
    }

    private async Task LoadAsync()
    {
        message = await Mail.FindMessagesAsync([Id]) is [var found] ? found : null;
        isGone = message is null;
    }

    private Task WriteAsync(DraftSeed seed) => Compose.OpenAsync(seed);

    private void CreateRule(MessageSummary from)
    {
        Filters.SelectAccount(from.AccountId);
        Shell.OpenSettings("rules");
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    /// <summary>Marks change and messages move while the window is open.</summary>
    private void Follow() => _ = InvokeAsync(async () =>
    {
        if (!Mail.IsApplyingAction)
        {
            await LoadAsync();
            StateHasChanged();
        }
    });
}
