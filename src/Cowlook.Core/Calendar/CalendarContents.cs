namespace Cowlook.Core.Calendar;

/// <summary>What a collection takes. On SOGo every calendar is a task list as well.</summary>
[Flags]
public enum CalendarContents
{
    None = 0,
    Events = 1,
    Tasks = 2
}
