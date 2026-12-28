namespace Cowlook.Core.Calendar;

/// <summary>A calendar or a task list as the server describes it.</summary>
/// <param name="Color">In the form <c>#RRGGBB</c>.</param>
/// <param name="OwnerAddress">Null if the server does not say or if it is no mail address.</param>
/// <param name="ChangeMarker">Opaque; differs when the content may have changed. Null if the server has none.</param>
public sealed record RemoteCalendar(
    string Key,
    string Name,
    string? Description,
    string? Color,
    string? OwnerAddress,
    CalendarAccess Access,
    CalendarKind Kind,
    CalendarContents Contents,
    CalendarCapabilities Capabilities,
    CalendarLimits Limits,
    string? ChangeMarker);
