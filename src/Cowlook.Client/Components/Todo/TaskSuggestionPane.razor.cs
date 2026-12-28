using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Todo;

/// <summary>What could be taken into My Day.</summary>
public sealed partial class TaskSuggestionPane : IDisposable
{
    private ElementReference title;

    [Inject] private ITaskService Tasks { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Closed { get; set; }
    [Parameter] public EventCallback<TaskSummary> Opened { get; set; }

    public void Dispose() => Tasks.Changed -= Refresh;

    protected override void OnInitialized() => Tasks.Changed += Refresh;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await title.FocusAsync();
        }
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
