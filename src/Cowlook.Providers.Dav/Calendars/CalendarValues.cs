using System.Globalization;
using System.Text;
using Cowlook.Core.Calendar;
using NodaTime;
using NodaTime.Text;

namespace Cowlook.Providers.Dav.Calendars;

/// <summary>Values of iCalendar: dates, times, durations and offsets.</summary>
internal static class CalendarValues
{
    private static readonly LocalDateTimePattern TimePattern =
        LocalDateTimePattern.CreateWithInvariantCulture("uuuuMMdd'T'HHmmss");

    private static readonly LocalDatePattern DatePattern = LocalDatePattern.CreateWithInvariantCulture("uuuuMMdd");

    /// <summary>
    /// Reads a date or a time. The form of the value decides, not its VALUE parameter, because many programs forget it.
    /// </summary>
    /// <param name="zone">The zone of the TZID parameter. A value in UTC does not need it.</param>
    public static EventTime? ReadTime(string value, ZoneResolution? zone, string? sourceZoneId = null)
    {
        value = value.Trim();
        if (value.Length == 8)
        {
            return DatePattern.Parse(value) is { Success: true } date && IsUsable(date.Value) ? EventTime.AllDay(date.Value) : null;
        }

        var isUtc = value.EndsWith('Z') || value.EndsWith('z');
        var text = isUtc ? value[..^1] : value;
        if (text.Length == 15 && text.EndsWith("60", StringComparison.Ordinal))
        {
            text = text[..13] + "59";
        }

        if (TimePattern.Parse(text.ToUpperInvariant()) is not { Success: true, Value: var local } || !IsUsable(local.Date))
        {
            return null;
        }

        return isUtc ? EventTime.Utc(local.InUtc().ToInstant())
            : zone is null ? EventTime.Floating(local)
            : EventTime.Zoned(local, zone.Zone, sourceZoneId, zone.Source);
    }

    public static Instant? ReadInstant(string? value) => value is null ? null : ReadTime(value, null)?.CoarseInstant;

    public static string FormatDate(LocalDate date) => DatePattern.Format(date);

    public static string FormatLocal(LocalDateTime time) => TimePattern.Format(time);

    public static string FormatInstant(Instant instant) => TimePattern.Format(instant.InUtc().LocalDateTime) + "Z";

    /// <summary>The value of a time without its parameters. A time the zone skips is written as it was meant.</summary>
    public static string FormatTime(EventTime time) => time.Kind switch
    {
        TimeKind.Date => FormatDate(time.Date),
        TimeKind.Utc => FormatInstant(time.Instant!.Value),
        _ => FormatLocal(time.Nominal)
    };

    /// <summary>Reads a DURATION. Weeks and days stay nominal.</summary>
    /// <param name="sign">1 or -1. A period itself has no sign.</param>
    public static Period? ReadPeriod(string value, out int sign)
    {
        value = value.Trim().ToUpperInvariant();
        sign = value.StartsWith('-') ? -1 : 1;
        value = value.TrimStart('+', '-');
        if (!value.StartsWith('P') || value.Length < 3)
        {
            return null;
        }

        var builder = new PeriodBuilder();
        var isTime = false;
        var number = -1;
        foreach (var character in value.AsSpan(1))
        {
            if (char.IsAsciiDigit(character))
            {
                number = (Math.Max(number, 0) * 10) + character - '0';
                if (number > 100_000_000)
                {
                    return null;
                }

                continue;
            }

            switch (character)
            {
                case 'T' when !isTime && number < 0:
                    isTime = true;
                    continue;
                case 'W' when !isTime && number >= 0:
                    builder.Weeks += number;
                    break;
                case 'D' when !isTime && number >= 0:
                    builder.Days += number;
                    break;
                case 'H' when isTime && number >= 0:
                    builder.Hours += number;
                    break;
                case 'M' when isTime && number >= 0:
                    builder.Minutes += number;
                    break;
                case 'S' when isTime && number >= 0:
                    builder.Seconds += number;
                    break;
                default:
                    return null;
            }

            number = -1;
        }

        var period = builder.Build();
        return number >= 0 || period.Weeks > 5_000 || period.Days > 36_500 ? null : period;
    }

    /// <summary>Reads a DURATION as exact time: a day has 24 hours.</summary>
    public static Duration? ReadDuration(string value) => ReadPeriod(value, out var sign) is { } period
        ? sign * (Duration.FromDays((period.Weeks * 7) + period.Days) + Duration.FromHours(period.Hours)
            + Duration.FromMinutes(period.Minutes) + Duration.FromSeconds(period.Seconds))
        : null;

    public static string FormatDuration(Duration duration)
    {
        var result = new StringBuilder(duration < Duration.Zero ? "-P" : "P");
        var seconds = Math.Abs((long)duration.TotalSeconds);
        if (seconds >= 86_400)
        {
            result.Append(CultureInfo.InvariantCulture, $"{seconds / 86_400}D");
            seconds %= 86_400;
        }

        if (seconds > 0 || duration == Duration.Zero)
        {
            result.Append('T');
            foreach (var (unit, length) in new[] { ('H', 3600), ('M', 60), ('S', 1) })
            {
                if (seconds >= length || (duration == Duration.Zero && unit == 'S'))
                {
                    result.Append(CultureInfo.InvariantCulture, $"{seconds / length}{unit}");
                    seconds %= length;
                }
            }
        }

        return result.ToString();
    }

    /// <summary>Reads UTC-OFFSET: a sign, hours, minutes and possibly seconds.</summary>
    public static Offset? ReadOffset(string? value)
    {
        value = value?.Trim();
        if (value is not { Length: 5 or 7 } || value[0] is not ('+' or '-')
            || !int.TryParse(value.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var digits))
        {
            return null;
        }

        digits = value.Length == 5 ? digits * 100 : digits;
        var seconds = (digits / 10_000 * 3600) + (digits / 100 % 100 * 60) + (digits % 100);
        return seconds > 18 * 3600 ? null : Offset.FromSeconds(value[0] == '-' ? -seconds : seconds);
    }

    public static string FormatOffset(Offset offset)
    {
        var seconds = Math.Abs(offset.Seconds);
        var text = string.Create(CultureInfo.InvariantCulture, $"{(offset.Seconds < 0 ? '-' : '+')}{seconds / 3600:00}{seconds / 60 % 60:00}");
        return seconds % 60 == 0 ? text : text + (seconds % 60).ToString("00", CultureInfo.InvariantCulture);
    }

    // Arithmetic near the ends of the calendar would overflow.
    private static bool IsUsable(LocalDate date) => date.Year is > 1 and < 9990;

    /// <summary>Drops the opacity some servers add. Anything else is no colour.</summary>
    public static string? ReadColor(string? text) =>
        text is ['#', ..] && text.Length is 7 or 9 && text.Skip(1).All(char.IsAsciiHexDigit)
            ? text[..7].ToUpperInvariant()
            : null;
}
