using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Calendars;

/// <summary>Who takes part in a meeting, and what they have answered.</summary>
public sealed partial class AttendeeList
{
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public EventDetail Detail { get; set; } = default!;
}
