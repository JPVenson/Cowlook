namespace Cowlook.Core.Calendar;

/// <summary>Reads calendar text. It never throws on bad input but says so in the status.</summary>
public interface ICalendarObjectParser
{
    ParsedCalendarObject Parse(string raw, ParseLimits limits);
}
