namespace Cowlook.Contracts;

/// <summary>Who sends the mail about a meeting: <c>server</c> means the calendar server, <c>none</c> means nobody (D-27).</summary>
/// <param name="OrganizerMail">Invitations, updates and cancellations.</param>
/// <param name="Replies">Answers to invitations.</param>
public sealed record CalendarScheduling(string OrganizerMail, string Replies);
