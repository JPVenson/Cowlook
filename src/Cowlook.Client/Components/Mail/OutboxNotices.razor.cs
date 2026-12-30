using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

/// <summary>Tells about messages on their way: undo, sent, and whatever needs a decision (specs/ui-03, sections 10.4 and 12.3).</summary>
public sealed partial class OutboxNotices : IDisposable
{
    private static readonly TimeSpan SentIsShownFor = TimeSpan.FromSeconds(4);

    private readonly HashSet<Guid> leaving = [];
    private ITimer? timer;
    private Guid? sending;

    [Inject] private IOutboxService Outbox { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>Somebody wants to go on writing this draft.</summary>
    [Parameter] public EventCallback<Guid> DraftOpened { get; set; }

    public void Dispose()
    {
        Outbox.Changed -= Refresh;
        timer?.Dispose();
    }

    protected override void OnInitialized()
    {
        Outbox.Changed += Refresh;

        // Counts down, and nothing else. Without a notice it renders nothing.
        timer = Clock.CreateTimer(_ =>
        {
            if (Outbox.Notices.Count > 0)
            {
                Refresh();
            }
        }, null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
    }

    protected override void OnAfterRender(bool firstRender)
    {
        foreach (var item in Outbox.Notices.Where(item => item.State == "done" && item.Warnings.Count == 0 && leaving.Add(item.Id)))
        {
            _ = DismissLaterAsync(item.Id);
        }
    }

    private int SecondsLeft(OutboxItem item) => (int)Math.Ceiling(((item.NotBefore ?? default) - Clock.GetUtcNow()).TotalSeconds);

    private string TextOf(OutboxItem item) => item.State switch
    {
        "scheduled" or "running" => Text["Sending"],
        "waiting" => Text["WaitingToSend"],
        "done" => Text[item.Warnings.Count > 0 ? "SentWithoutCopy" : "MessageSent"],
        "failed" => $"{(item.IsHiddenCopy ? Text.Format("HiddenCopyNotSent", string.Join(", ", item.Recipients)) : Text["NotSent"])} {Text.Problem(item.Problem ?? "")}",
        "unknown" when item.IsHiddenCopy => Text.Format("HiddenCopyUnknown", string.Join(", ", item.Recipients)),
        _ => Text["UnknownOutcome"]
    };

    private async Task DismissLaterAsync(Guid id)
    {
        await Task.Delay(SentIsShownFor, Clock);
        Outbox.Dismiss(id);
    }

    private async Task CancelAsync(Guid id)
    {
        if (await Outbox.CancelAsync(id) is { } draft)
        {
            await DraftOpened.InvokeAsync(draft);
        }
    }

    private async Task SendWithoutAsync(OutboxItem item)
    {
        sending = item.Id;
        if (!await Outbox.SendWithoutRefusedAsync(item, Settings.UndoSeconds))
        {
            // Somebody else has changed the draft, or it is gone. The person sees what there is.
            await OpenAsync(item);
        }

        sending = null;
    }

    private async Task StoreCopyAsync(OutboxItem item)
    {
        sending = item.Id;
        if (await Outbox.StoreSentCopyAsync(item.Id))
        {
            Outbox.Dismiss(item.Id);
        }

        sending = null;
    }

    private Task OpenAsync(OutboxItem item)
    {
        Outbox.Dismiss(item.Id);
        return DraftOpened.InvokeAsync(item.DraftId);
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
