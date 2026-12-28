using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Sharing;

/// <summary>Adds task lists or address books of colleagues. For calendars it is one of the ways in the dialog that adds them.</summary>
public sealed partial class SharedCalendarDialog
{
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public Guid AccountId { get; set; }
    [Parameter] public string? Owner { get; set; }
    [Parameter] public bool IsForBooks { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    private string Title => IsForBooks ? "Share.book.add" : "Share.list.add";

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Closed.InvokeAsync() : Task.CompletedTask;
}
