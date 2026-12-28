using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Cowlook.Client.Pages;

/// <summary>
/// A message being written in a window of its own (specs/ui-03, 3.3). It shows nothing but the form, and closes with it. The window the
/// message comes from tells how the sending went on.
/// </summary>
public sealed partial class ComposePage : IAsyncDisposable
{
    private const string Path = "mail/compose/";

    private ScriptModule? module;
    private string? title;

    [Inject] private IComposeService Compose { get; set; } = default!;
    [Inject] private ISessionService Session { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public Guid Id { get; set; }

    private ScriptModule Module => module ??= new(Script, "./Pages/ComposePage.razor.js");

    public static string AddressOf(Guid draftId) => $"{Path}{draftId}";

    /// <summary>Whether this window is there for one message only.</summary>
    public static bool IsShown(NavigationManager navigation) => navigation.ToBaseRelativePath(navigation.Uri).StartsWith(Path, StringComparison.Ordinal);

    public ValueTask DisposeAsync()
    {
        Compose.Changed -= Refresh;
        return module?.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    protected override void OnInitialized() => Compose.Changed += Refresh;

    protected override Task OnParametersSetAsync() => Compose.Active?.Id == Id ? Task.CompletedTask : Compose.OpenAsync(Id);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // The list of windows of the computer shows what each of them is about.
        var current = Compose.Active is { Subject.Length: > 0 } session ? session.Subject : Text["New"];
        if (current != title)
        {
            title = current;
            await Module.RunAsync("name", $"{current} - {Session.Ui.ProductName}");
        }
    }

    private async Task LeaveAsync()
    {
        // Only a window that was opened by a page can be closed by one. In any other the person goes on with their mail.
        if (!await Module.GetAsync("close", false))
        {
            Navigation.NavigateTo("mail");
        }
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
