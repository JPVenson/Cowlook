using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Change">
/// <c>add</c>: store the event without an answer. <c>update</c>: take over a newer version without an answer. <c>reply</c>: record the
/// answer of an attendee. <c>cancel</c>: mark the event as cancelled.
/// <c>time</c>: give the meeting the time an attendee suggests, and tell everybody. What does not fit the message or has been done is no error.
/// </param>
/// <param name="CalendarId">For <c>add</c>. Null for the default calendar of the account.</param>
public sealed record InvitationApplyRequest(
    [Required, AllowedValues("add", "update", "reply", "cancel", "time")] string Change, [Required, StringLength(64)] string Zone, Guid? CalendarId = null);
