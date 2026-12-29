using System.Text;
using Cowlook.Core.Calendar;
using NodaTime;
using NodaTime.Text;

namespace Cowlook.Providers.Graph;

/// <summary>Writes the lines of a calendar text (RFC 5545).</summary>
internal sealed class CalendarText
{
    private const int MaxLine = 75;
    private static readonly LocalDateTimePattern Times = LocalDateTimePattern.CreateWithInvariantCulture("uuuuMMdd'T'HHmmss");
    private static readonly LocalDatePattern Dates = LocalDatePattern.CreateWithInvariantCulture("uuuuMMdd");
    private readonly StringBuilder _text = new();

    public static string Date(LocalDate date) => Dates.Format(date);

    public static string Utc(Instant instant) => Times.Format(instant.InUtc().LocalDateTime) + "Z";

    /// <summary>The value of a parameter, in quotes. What would end them is left out.</summary>
    public static string Quote(string value) => $"\"{string.Concat(value.Where(sign => sign != '"' && !char.IsControl(sign)))}\"";

    public void Raw(string lines) => _text.Append(lines.ReplaceLineEndings("\r\n").TrimEnd()).Append("\r\n");

    /// <summary>A line whose value needs no escaping. No line break gets through, because it would begin another property.</summary>
    public void Line(string line)
    {
        var length = 0;
        foreach (var rune in line.EnumerateRunes().Where(rune => !Rune.IsControl(rune)))
        {
            if (length + rune.Utf8SequenceLength > MaxLine)
            {
                _text.Append("\r\n ");
                length = 1;
            }

            _text.Append(rune);
            length += rune.Utf8SequenceLength;
        }

        _text.Append("\r\n");
    }

    public void Text(string name, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            Line($"{name}:{Escape(value)}");
        }
    }

    public void Time(string name, EventTime time) => Line(time.Kind switch
    {
        TimeKind.Date => $"{name};VALUE=DATE:{Date(time.Date)}",
        TimeKind.Zoned => $"{name};TZID={time.Zone!.Id}:{Times.Format(time.Nominal)}",
        _ => $"{name}:{Utc(time.CoarseInstant)}"
    });

    public static string Escape(string value) => value.ReplaceLineEndings("\n").Replace("\\", "\\\\", StringComparison.Ordinal).Replace(";", "\\;", StringComparison.Ordinal)
        .Replace(",", "\\,", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);

    public override string ToString() => _text.ToString();
}
