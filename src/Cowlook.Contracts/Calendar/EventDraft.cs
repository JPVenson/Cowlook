using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>A new event. A missing member means "none".</summary>
/// <param name="End">Exclusive and of the same kind as the start.</param>
/// <param name="ShowAs">Null means <c>free</c> for whole days and <c>busy</c> for everything else.</param>
/// <param name="Attendees">Needs a calendar with <see cref="CalendarSummary.CanInvite"/>. The server sends the invitations.</param>
/// <param name="JoinUrl">Where people meet online.</param>
/// <param name="Links">Pages and files on the web. Needs a calendar with <see cref="CalendarSummary.CanLink"/>, as <paramref name="JoinUrl"/> does.</param>
public sealed record EventDraft(
    [Required] EventTime Start,
    [Required] EventTime End,
    [StringLength(255)] string? Title = null,
    [StringLength(255)] string? Location = null,
    [StringLength(32_000)] string? Description = null,
    [AllowedValues("free", "tentative", "busy", "outOfOffice", "workingElsewhere", null)] string? ShowAs = null,
    [AllowedValues("normal", "private", "confidential")] string Classification = "normal",
    [ItemCount(50)] IReadOnlyList<string>? Categories = null,
    [ItemCount(20)] IReadOnlyList<ReminderDraft>? Reminders = null,
    Recurrence? Recurrence = null,
    [ItemCount(500)] IReadOnlyList<AttendeeDraft>? Attendees = null,
    [StringLength(1000)] string? JoinUrl = null,
    [ItemCount(20)] IReadOnlyList<EventLink>? Links = null);
