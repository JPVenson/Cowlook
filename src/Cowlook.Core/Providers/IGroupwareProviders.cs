using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;

namespace Cowlook.Core.Providers;

/// <summary>Calendars, task lists and address books of one account. It holds no connection and needs no disposal.</summary>
public interface IGroupwareProviders
{
    ICalendarProvider Calendars { get; }

    IContactsProvider Contacts { get; }
}
