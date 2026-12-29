using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Calendars;

/// <summary>A link or a file at an event. A link opens in a new tab, a file is saved.</summary>
public sealed partial class EventFile
{
    [Inject] private ICalendarService Service { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public Guid EventId { get; set; }
    [Parameter, EditorRequired] public EventAttachment File { get; set; } = default!;

    private static bool IsWeb(string address) => Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http";
}
