namespace Cowlook.Core.Calendar;

public enum CalendarEditProblem
{
    /// <summary>The stored text cannot be read well enough to be changed safely.</summary>
    Unreadable,

    /// <summary>The key names no occurrence of the series.</summary>
    OccurrenceNotFound,

    /// <summary>The edit would orphan changed or deleted occurrences. The caller has to choose.</summary>
    ExceptionsAffected,

    /// <summary>More than the time of day changes, so occurrences cannot move along.</summary>
    ShiftNotPossible,

    /// <summary>The rule is too unusual for this edit.</summary>
    RecurrenceUnsupported,

    /// <summary>The new start is not the first occurrence of the rule.</summary>
    StartOutsidePattern,

    /// <summary>The end is before the start, or both are of different kinds.</summary>
    InvalidTimes,

    /// <summary>The first occurrence was named. The caller edits the whole series instead.</summary>
    IsFirstOccurrence,

    /// <summary>The person to answer for is not invited.</summary>
    AttendeeNotFound
}
