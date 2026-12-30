using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Mail;

public sealed partial class ReadingPane : IAsyncDisposable
{
    [Inject] private IReadingService Reading { get; set; } = default!;
    [Inject] private IComposeService Compose { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    /// <summary>Back to the list, where the message has taken its place.</summary>
    [Parameter] public EventCallback Back { get; set; }

    /// <summary>Somebody does not want to see the message any more.</summary>
    [Parameter] public EventCallback MessageClosed { get; set; }

    /// <summary>Somebody wants to answer or forward a message.</summary>
    [Parameter] public EventCallback<DraftSeed> Write { get; set; }

    /// <summary>A message was sent, or its form was closed.</summary>
    [Parameter] public EventCallback Closed { get; set; }

    [Parameter] public EventCallback<MessageSummary> CreateRule { get; set; }

    private ElementReference subject, host;
    private ScriptModule? module;
    private Guid? shownMessage;
    private bool focusesSubject;

    /// <summary>The form fills the pane, unless it answers a message that is shown here.</summary>
    private bool IsWriting => Compose.Active is { } session && !Reading.Messages.Any(message => message.Id == session.SourceMessageId);

    private bool IsSubjectShown => !IsWriting && Reading.RowId is not null && Reading.Messages.Count > 0;

    /// <summary>Gives the focus to the subject as soon as it is on the screen. It may be drawn only after somebody has asked for it.</summary>
    public ValueTask FocusSubjectAsync()
    {
        focusesSubject = Reading.RowId is not null;
        StateHasChanged();
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        Reading.Changed -= Refresh;
        Compose.Changed -= Refresh;
        return module?.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    protected override void OnInitialized()
    {
        Reading.Changed += Refresh;
        Compose.Changed += Refresh;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusesSubject && IsSubjectShown)
        {
            focusesSubject = false;
            await subject.FocusAsync();
        }

        // One message of many was chosen. It may come only with the rest of the conversation.
        if (Reading.WantedMessage is null || !Reading.Messages.Any(message => message.Id == Reading.WantedMessage))
        {
            shownMessage = null;
        }
        else if (shownMessage != Reading.WantedMessage)
        {
            shownMessage = Reading.WantedMessage;
            module ??= new(Script, "./Components/Mail/ReadingPane.razor.js");
            await module.RunAsync("reveal", host, shownMessage);
        }
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
