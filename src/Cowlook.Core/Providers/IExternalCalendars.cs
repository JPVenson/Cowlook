using Cowlook.Core.Calendar;

namespace Cowlook.Core.Providers;

/// <summary>The calendars of one user at another server, with the connections to it.</summary>
public interface IExternalCalendars : IDisposable
{
    ICalendarProvider Provider { get; }
}
