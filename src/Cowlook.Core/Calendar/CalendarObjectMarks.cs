namespace Cowlook.Core.Calendar;

/// <summary>Peculiarities of a stored resource that the editor and the user should know.</summary>
[Flags]
public enum CalendarObjectMarks
{
    None = 0,

    /// <summary>An exception was written with RANGE=THISANDFUTURE. It is read as an exception of one occurrence.</summary>
    HasThisAndFuture = 1,

    /// <summary>There is a second rule or an EXRULE. Only the first rule counts, and only single occurrences can be edited.</summary>
    HasSeveralRules = 2,

    /// <summary>Exceptions without their series, as an attendee of single occurrences receives them.</summary>
    OrphanExceptions = 4,

    /// <summary>A zone was unknown and a fixed offset is used instead.</summary>
    ZoneFallback = 8,

    /// <summary>The text holds more than one UID. It is read but not edited.</summary>
    HasSeveralUids = 16
}
