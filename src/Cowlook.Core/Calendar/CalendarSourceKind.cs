namespace Cowlook.Core.Calendar;

/// <summary>Where calendars come from that are not at the account's own server.</summary>
public enum CalendarSourceKind
{
    /// <summary>One iCalendar file at an address, read-only.</summary>
    Web,

    /// <summary>All calendars of a user at another CalDAV server.</summary>
    Server,

    /// <summary>The holidays of a country or of a part of it, worked out by cowlook.</summary>
    Holidays,

    /// <summary>The birthdays in the address books of the person.</summary>
    Birthdays
}
