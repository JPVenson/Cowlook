using Cowlook.Providers.Dav.Text;

namespace Cowlook.Providers.Dav.Calendars;

/// <summary>Terms of iCalendar that several classes share.</summary>
internal static class CalendarObject
{
    public const string ProductId = "-//cowlook//cowlook//EN";

    public static bool IsItem(ContentComponent component) => component.Name is "VEVENT" or "VTODO";
}
