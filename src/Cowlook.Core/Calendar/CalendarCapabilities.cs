namespace Cowlook.Core.Calendar;

/// <summary>What can be done with one calendar (architecture/09, 3.3). The user interface hides the rest.</summary>
[Flags]
public enum CalendarCapabilities : long
{
    None = 0,

    /// <summary>Create, change and delete events and tasks.</summary>
    WriteEvents = 1 << 0,

    /// <summary>Rename and delete the calendar.</summary>
    ManageCalendar = 1 << 1,

    /// <summary>The server stores a free colour.</summary>
    ServerColor = 1 << 2,

    FloatingTimes = 1 << 3,

    /// <summary>Any rule. Without it only the six patterns of the editor.</summary>
    FreeFormRecurrence = 1 << 4,

    ExtraDates = 1 << 5,
    EmailReminders = 1 << 6,
    ShowAsExtended = 1 << 7,
    Classification = 1 << 8,
    Categories = 1 << 9,

    /// <summary>Off if nobody would send the invitations, and in calendars of other users (D-96).</summary>
    Attendees = 1 << 10,

    FreeBusyLookup = 1 << 11,
    Attachments = 1 << 12,
    ProposeNewTime = 1 << 13,
    HtmlDescription = 1 << 14,
    ServerReminderState = 1 << 15,
    SchedulingMessage = 1 << 16,

    /// <summary>The owner can decide who else may use the calendar.</summary>
    Sharing = 1 << 17,

    /// <summary>It belongs to a colleague and can be taken out of the list.</summary>
    Unsubscribe = 1 << 18,

    /// <summary>
    /// A task that repeats is one task at a time. The server makes the next one when it is done, and a reminder is a time instead of a
    /// distance from the due date.
    /// </summary>
    RollingTasks = 1 << 19,

    /// <summary>The owner can decide whether events here make them busy for others (RFC 6638, 9.1).</summary>
    BusyChoice = 1 << 20,

    /// <summary>The state of that choice, which the server tells with everything else: nobody sees from outside that somebody is busy here.</summary>
    LeftOutOfBusy = 1 << 21
}
