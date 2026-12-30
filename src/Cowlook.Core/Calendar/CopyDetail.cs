namespace Cowlook.Core.Calendar;

/// <summary>How much of an event somebody else gets to see.</summary>
public enum CopyDetail
{
    /// <summary>Everything but the people and what is personal.</summary>
    Everything,

    /// <summary>Title and time.</summary>
    Titles,

    /// <summary>Only that there is something.</summary>
    Busy
}
