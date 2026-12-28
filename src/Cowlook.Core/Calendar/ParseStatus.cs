namespace Cowlook.Core.Calendar;

public enum ParseStatus
{
    Ok,

    /// <summary>Damaged in a way that has one obvious reading, or a part was skipped.</summary>
    Partial,

    Failed,

    /// <summary>One of the <see cref="ParseLimits"/> was exceeded.</summary>
    TooLarge
}
