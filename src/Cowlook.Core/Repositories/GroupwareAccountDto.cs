using Cowlook.Core.Calendar;

namespace Cowlook.Core.Repositories;

/// <summary>What the calendar server says about an account.</summary>
/// <param name="UserAddresses">Every address the server recognises as this person.</param>
/// <param name="OrganizerAddress">The one address that can organise a meeting, or null.</param>
public sealed record GroupwareAccountDto(
    IReadOnlyList<string> UserAddresses, string? OrganizerAddress, SchedulingMode OrganizerMail, SchedulingMode Replies, bool CanCreateCalendars);
