namespace Cowlook.Core.Calendar;

/// <param name="OrganizerMail">Invitations, updates and cancellations.</param>
public sealed record SchedulingModes(SchedulingMode OrganizerMail, SchedulingMode Replies);
