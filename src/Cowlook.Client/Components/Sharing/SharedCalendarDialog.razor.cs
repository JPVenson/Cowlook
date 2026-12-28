using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Sharing;

/// <summary>Adds task lists of colleagues. For calendars it is one of the ways in the dialog that adds them.</summary>
public sealed partial class SharedCalendarDialog
{
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public Guid AccountId { get; set; }
    [Parameter] public string? Owner { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Closed.InvokeAsync() : Task.CompletedTask;
}
