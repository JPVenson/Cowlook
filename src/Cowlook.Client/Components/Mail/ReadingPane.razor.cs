using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

public sealed partial class ReadingPane : IDisposable
{
    [Inject] private IReadingService Reading { get; set; } = default!;
    [Inject] private ISelectionService Selection { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Back { get; set; }
    [Parameter] public EventCallback<ComposeRequest> Compose { get; set; }

    private ElementReference subject;

    public ValueTask FocusSubjectAsync() => Reading.RowId is null ? ValueTask.CompletedTask : subject.FocusAsync();

    public void Dispose()
    {
        Reading.Changed -= Refresh;
        Selection.Changed -= Refresh;
    }

    protected override void OnInitialized()
    {
        Reading.Changed += Refresh;
        Selection.Changed += Refresh;
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
