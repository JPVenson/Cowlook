using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

public sealed partial class ReadingPane : IDisposable
{
    [Inject] private IReadingService Reading { get; set; } = default!;
    [Inject] private ISelectionService Selection { get; set; } = default!;
    [Inject] private IComposeService Compose { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Back { get; set; }

    /// <summary>Somebody wants to answer or forward a message.</summary>
    [Parameter] public EventCallback<DraftSeed> Write { get; set; }

    /// <summary>A message was sent, or its form was closed.</summary>
    [Parameter] public EventCallback Closed { get; set; }

    [Parameter] public EventCallback<MessageSummary> CreateRule { get; set; }

    private ElementReference subject;

    /// <summary>The form fills the pane, unless it answers a message that is shown here.</summary>
    private bool IsWriting => Compose.Active is { } session && !Reading.Messages.Any(message => message.Id == session.SourceMessageId);

    public ValueTask FocusSubjectAsync() => Reading.RowId is null ? ValueTask.CompletedTask : subject.FocusAsync();

    public void Dispose()
    {
        Reading.Changed -= Refresh;
        Selection.Changed -= Refresh;
        Compose.Changed -= Refresh;
    }

    protected override void OnInitialized()
    {
        Reading.Changed += Refresh;
        Selection.Changed += Refresh;
        Compose.Changed += Refresh;
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
