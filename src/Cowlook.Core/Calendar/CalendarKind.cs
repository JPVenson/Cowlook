namespace Cowlook.Core.Calendar;

public enum CalendarKind
{
    Own,
    SharedWithMe,

    /// <summary>Read-only, fetched from the web by the calendar server or by cowlook.</summary>
    Subscription,

    /// <summary>At another server that the person has added. The own server knows nothing about it.</summary>
    External
}
