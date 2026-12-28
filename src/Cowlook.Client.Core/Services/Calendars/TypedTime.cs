using System.Globalization;
using System.Text.RegularExpressions;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>A time of day as people type it: <c>9</c>, <c>930</c>, <c>9:30</c>, <c>9.30 Uhr</c>, <c>14h</c>, <c>2pm</c>.</summary>
public static partial class TypedTime
{
    /// <param name="hasHalves">The person reads times with AM and PM. Without one of them the half of the day of <paramref name="before"/> is meant.</param>
    public static bool TryRead(string text, bool hasHalves, TimeOnly before, out TimeOnly time)
    {
        time = default;
        if (Clock().Match(text) is not { Success: true } match)
        {
            return false;
        }

        var hour = int.Parse(match.Groups["hour"].Value, CultureInfo.InvariantCulture);
        var minute = match.Groups["minute"] is { Length: > 0 } typed ? int.Parse(typed.Value, CultureInfo.InvariantCulture) : 0;
        var half = match.Groups["half"].Value.ToUpperInvariant();
        if (minute > 59 || hour > 23 || (half.Length > 0 && hour is 0 or > 12))
        {
            return false;
        }

        if (half.Length > 0)
        {
            hour = (hour % 12) + (half == "P" ? 12 : 0);
        }
        else if (hasHalves && hour is > 0 and < 12 && before.Hour >= 12)
        {
            hour += 12;
        }

        time = new(hour, minute);
        return true;
    }

    [GeneratedRegex(@"^\s*(?<hour>\d{1,2}?)(\s*[:.,h]\s*)?(?<minute>\d{2})?\s*(h|uhr|o'?clock)?\s*((?<half>[ap])\.?\s*(m\.?)?)?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Clock();
}
