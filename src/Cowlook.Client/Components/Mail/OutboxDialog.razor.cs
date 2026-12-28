using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

/// <summary>What has not left yet.</summary>
public sealed partial class OutboxDialog : IDisposable
{
    private ElementReference closeButton;
    private OutboxItem? moved;
    private Guid? storing;

    [Inject] private IOutboxService Outbox { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Close { get; set; }
    [Parameter] public EventCallback<Guid> DraftOpened { get; set; }

    public void Dispose() => Outbox.Changed -= Refresh;

    protected override void OnInitialized() => Outbox.Changed += Refresh;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await closeButton.FocusAsync();
        }
    }

    private string StateOf(OutboxItem item) => item.State switch
    {
        "scheduled" when item.NotBefore is { } time => string.Format(Text.Culture, Text["ScheduledFor"], time.ToLocalTime().ToString("f", Text.Culture)),
        "waiting" => Text["WaitingToSend"],
        "failed" => $"{Text["NotSent"]} {Text.Problem(item.Problem ?? "")}",
        "unknown" => Text["UnknownOutcome"],
        "done" => Text["SentWithoutCopy"],
        _ => Text["Sending"]
    };

    private Task RescheduleAsync(Guid id, DateTimeOffset? time)
    {
        moved = null;
        return Outbox.RescheduleAsync(id, time);
    }

    private async Task StoreAsync(Guid id)
    {
        storing = id;
        await Outbox.StoreSentCopyAsync(id);
        storing = null;
    }

    private async Task CancelAsync(Guid id)
    {
        if (await Outbox.CancelAsync(id) is { } draft)
        {
            await DraftOpened.InvokeAsync(draft);
        }
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
