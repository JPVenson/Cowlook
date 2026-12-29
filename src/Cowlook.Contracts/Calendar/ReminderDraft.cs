using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>A reminder to be stored. Exactly one of the first three members is needed.</summary>
/// <param name="Key">Keeps an existing reminder untouched, also one that cowlook could not create.</param>
/// <param name="MinutesBefore">See <see cref="ReminderSummary.MinutesBefore"/>.</param>
/// <param name="At">A fixed time.</param>
/// <param name="Action"><c>display</c>, or <c>email</c> where the calendar has <see cref="CalendarSummary.CanRemindByMail"/>.</param>
public sealed record ReminderDraft([StringLength(1024)] string? Key = null, [Range(-525_600, 525_600)] int? MinutesBefore = null, DateTimeOffset? At = null,
    [AllowedValues("display", "email")] string Action = "display");
