using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>New values. A missing member stays as it is; an empty text or list clears the field.</summary>
/// <param name="Start">Always together with the end.</param>
/// <param name="Recurrence">Not for a single occurrence. To make a series a single event, see <see cref="EventChangeRequest.StopRepeating"/>.</param>
/// <param name="Reminders">The whole list.</param>
/// <param name="Attendees">The whole list. The answers of people who stay are kept.</param>
/// <param name="Links">The whole list. Files that lie inside of the event stay.</param>
public sealed record EventPatch(
    EventTime? Start = null,
    EventTime? End = null,
    [StringLength(255)] string? Title = null,
    [StringLength(255)] string? Location = null,
    [StringLength(32_000)] string? Description = null,
    [AllowedValues("free", "tentative", "busy", "outOfOffice", "workingElsewhere", null)] string? ShowAs = null,
    [AllowedValues("normal", "private", "confidential", null)] string? Classification = null,
    [ItemCount(50)] IReadOnlyList<string>? Categories = null,
    [ItemCount(20)] IReadOnlyList<ReminderDraft>? Reminders = null,
    Recurrence? Recurrence = null,
    [ItemCount(500)] IReadOnlyList<AttendeeDraft>? Attendees = null,
    [StringLength(1000)] string? JoinUrl = null,
    [ItemCount(20)] IReadOnlyList<EventLink>? Links = null);
