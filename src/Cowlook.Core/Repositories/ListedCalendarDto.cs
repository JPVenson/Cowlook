using Cowlook.Core.Calendar;

namespace Cowlook.Core.Repositories;

/// <summary>A calendar as the server lists it.</summary>
/// <param name="IsServerDefault">The one invitations arrive in.</param>
public sealed record ListedCalendarDto(
    string RemoteKey,
    string Name,
    string? Description,
    string? Color,
    string? OwnerAddress,
    CalendarAccess Access,
    CalendarKind Kind,
    CalendarContents Contents,
    CalendarCapabilities Capabilities,
    bool IsServerDefault);
