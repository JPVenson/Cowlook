namespace Cowlook.Contracts;

/// <param name="Items">Ordered by the time they are due.</param>
/// <param name="Until">Reminders after this time are not in the list. Ask again before it.</param>
public sealed record ReminderListResponse(IReadOnlyList<DueReminder> Items, DateTimeOffset Until);
