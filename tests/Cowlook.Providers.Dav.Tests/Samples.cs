using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav.Calendars;
using Cowlook.Providers.Dav.Recurrence;
using Cowlook.Providers.Dav.Zones;
using NodaTime;
using NodaTime.Text;

namespace Cowlook.Providers.Dav.Tests;

/// <summary>Shared objects and short notations.</summary>
internal static class Samples
{
    public static readonly TimeZoneCatalog Zones = new(TimeProvider.System);
    public static readonly RecurrenceExpander Expander = new(TimeProvider.System);
    public static readonly CalendarObjectParser Parser = new(Zones);
    public static readonly CalendarObjectEditor Editor = new(Zones, Expander);
    public static readonly OccurrenceBuilder Occurrences = new(Expander);
    public static readonly Instant Now = Instant.FromUtc(2027, 1, 2, 3, 4, 5);
    public static readonly EditContext Context = new(Now, ["me@example.org"]);

    private static readonly LocalDateTimePattern LocalPattern = LocalDateTimePattern.CreateWithInvariantCulture("uuuu-MM-dd'T'HH:mm");

    public static LocalDateTime Local(string text) => LocalPattern.Parse(text).GetValueOrThrow();

    public static EventTime In(string zone, string local) => EventTime.Zoned(Local(local), DateTimeZoneProviders.Tzdb[zone]);

    public static EventTime Day(int year, int month, int day) => EventTime.AllDay(new(year, month, day));

    public static Interval Window(int fromYear, int toYear) =>
        new(Instant.FromUtc(fromYear, 1, 1, 0, 0), Instant.FromUtc(toYear, 1, 1, 0, 0));

    /// <summary>Writes a time like the expected values of the tests: local, and with an offset if it has a zone.</summary>
    public static string Format(EventTime time) => time.Kind switch
    {
        TimeKind.Date => LocalDatePattern.Iso.Format(time.Date),
        TimeKind.Zoned => LocalPattern.Format(time.Local) + OffsetPattern.CreateWithInvariantCulture("+HH:mm")
            .Format(time.Zone!.GetUtcOffset(time.Instant!.Value)),
        TimeKind.Utc => LocalPattern.Format(time.Local) + "Z",
        _ => LocalPattern.Format(time.Local)
    };

    /// <summary>An iCalendar object with one component. Lines end with CRLF.</summary>
    public static string Calendar(params string[] body) => string.Join("\r\n",
        ["BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//Example//Test//EN", .. body, "END:VCALENDAR", ""]);

    public static string Event(params string[] lines) => Calendar(
        ["BEGIN:VEVENT", "UID:sample@example.org", "DTSTAMP:20260101T000000Z", .. lines, "END:VEVENT"]);

    public static ParsedCalendarObject Parse(string raw) => Parser.Parse(raw, ParseLimits.Stored);

    public static CalendarEvent ReadEvent(string raw) => (CalendarEvent)Parse(raw).Main!;
}
