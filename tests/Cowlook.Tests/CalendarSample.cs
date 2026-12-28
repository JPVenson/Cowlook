using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Contracts;

namespace Cowlook.Tests;

/// <summary>Events as the server describes them.</summary>
internal static class CalendarSample
{
    public static readonly Guid CalendarId = Guid.Parse("018f0000-0000-7000-8000-000000000001");
    public static readonly Guid AccountId = Guid.Parse("018f0000-0000-7000-8000-0000000000aa");

    /// <param name="start"><c>yyyy-MM-ddTHH:mm</c> in the display zone.</param>
    public static EventSummary Event(string start, string end, string title = "Event", bool isAllDay = false, string? key = null, Guid? id = null, string etag = "\"1\"") => new(
        id ?? Guid.CreateVersion7(), key, CalendarId, AccountId, key is null ? "single" : "occurrence", title, null,
        isAllDay ? EventTimes.On(DateOnly.Parse(start[..10], null)) : new("zoned", $"{start}:00", "Europe/Berlin"),
        isAllDay ? EventTimes.On(DateOnly.Parse(end[..10], null)) : new("zoned", $"{end}:00", "Europe/Berlin"),
        $"{start}:00", $"{end}:00", isAllDay, "busy", "normal", "confirmed", IsRecurring: key is not null, IsOrganizer: false, Organizer: null, MyResponse: null,
        HasAttendees: false, HasReminder: false, HasAttachments: false, [], null, CanEdit: true, CanRespond: false, etag);

    public static CalendarItem Item(string start, string end, string title = "Event", bool isAllDay = false) => CalendarItem.From(Event(start, end, title, isAllDay));

    public static EventDetail Detail(EventSummary summary, Recurrence? recurrence = null, params ReminderSummary[] reminders) =>
        new(summary, "Notes", [], reminders, recurrence, recurrence is null ? null : summary.Start, 0, CanEditSeries: true, HasUncertainZone: false, []);

    public static CalendarSummary Calendar(Guid? id = null, string name = "Calendar", bool isVisible = true, double order = 1, bool canWrite = true, bool isDefault = true) => new(
        id ?? CalendarId, AccountId, name, null, "#0078d4", "own", canWrite ? "owner" : "read", null, HoldsEvents: true, HoldsTasks: true, isVisible, order, RemindersEnabled: true,
        isDefault, IsDefaultTaskList: false, canWrite, CanManage: canWrite, CanInvite: false, new("none", "none"), IsLoaded: true);
}
