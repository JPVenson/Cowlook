namespace Cowlook.Core.Calendar;

/// <summary>The four kinds of time in a calendar (architecture/09, 6.2).</summary>
public enum TimeKind
{
    /// <summary>An absolute instant without a zone of its own.</summary>
    Utc,

    /// <summary>Wall-clock time in a named zone. It recurs in the wall-clock time of that zone.</summary>
    Zoned,

    /// <summary>The same wall-clock time in every zone.</summary>
    Floating,

    /// <summary>A date. It is never an instant and is never shifted.</summary>
    Date
}
