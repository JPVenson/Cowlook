namespace Cowlook.Core.Calendar;

/// <summary>What happens to changed and deleted occurrences when the start or the rule of their series changes.</summary>
public enum ExceptionHandling
{
    /// <summary>Refuse the edit and say how many there are.</summary>
    Fail,

    /// <summary>Move them by the same offset. Possible only if nothing but the time of day changes.</summary>
    Shift,

    /// <summary>Remove them, so that the occurrences follow the series again.</summary>
    Drop
}
