using System.Globalization;
using System.Text.Json.Nodes;
using Cowlook.Core.Calendar;
using Cowlook.Core.Providers;
using NodaTime;
using NodaTime.Text;

namespace Cowlook.Providers.Graph;

/// <summary>The six patterns of Microsoft Graph and the rules of a calendar text (architecture/13, 8.7).</summary>
internal static class RecurrenceMap
{
    private static readonly string[] Days = ["", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];
    private static readonly string[] ShortDays = ["", "MO", "TU", "WE", "TH", "FR", "SA", "SU"];
    private static readonly string[] Positions = ["last", "", "first", "second", "third", "fourth"];

    /// <param name="start">Of the series. The last day counts in its zone.</param>
    /// <returns>The value of an RRULE.</returns>
    public static string ToRule(JsonObject recurrence, EventTime start)
    {
        var (pattern, range) = ((JsonObject)recurrence["pattern"]!, (JsonObject)recurrence["range"]!);
        var days = string.Join(',', (pattern["daysOfWeek"] as JsonArray ?? []).Select(day => ShortDays[Array.IndexOf(Days, ((string?)day)?.ToLowerInvariant())]));
        var (month, day) = ((int?)pattern["month"], (int?)pattern["dayOfMonth"]);
        var position = ((string?)pattern["index"] ?? "first").ToLowerInvariant() is var word && word == "last" ? -1 : Math.Max(1, Array.IndexOf(Positions, word) - 1);
        var parts = new List<string>();
        switch (((string?)pattern["type"])?.ToLowerInvariant())
        {
            case "daily":
                parts.Add("FREQ=DAILY");
                break;
            case "weekly":
                parts.AddRange(["FREQ=WEEKLY", $"BYDAY={days}", $"WKST={ShortDays[Math.Max(1, Array.IndexOf(Days, ((string?)pattern["firstDayOfWeek"] ?? "sunday").ToLowerInvariant()))]}"]);
                break;
            case "absolutemonthly":
                parts.AddRange(["FREQ=MONTHLY", $"BYMONTHDAY={day}"]);
                break;
            case "relativemonthly":
                parts.AddRange(["FREQ=MONTHLY", $"BYDAY={days}", $"BYSETPOS={position}"]);
                break;
            case "absoluteyearly":
                parts.AddRange(["FREQ=YEARLY", $"BYMONTH={month}", $"BYMONTHDAY={day}"]);
                break;
            case "relativeyearly":
                parts.AddRange(["FREQ=YEARLY", $"BYMONTH={month}", $"BYDAY={days}", $"BYSETPOS={position}"]);
                break;
            default:
                throw new ProviderException(ProviderErrorKind.ProtocolViolation, "The service names an unknown pattern.");
        }

        parts.Insert(1, $"INTERVAL={Math.Max(1, (int?)pattern["interval"] ?? 1)}");
        switch (((string?)range["type"])?.ToLowerInvariant())
        {
            case "numbered":
                parts.Add($"COUNT={(int?)range["numberOfOccurrences"] ?? 1}");
                break;
            case "enddate" when LocalDatePattern.Iso.Parse((string?)range["endDate"] ?? "") is { Success: true, Value: var last }:
                parts.Add($"UNTIL={(start.Kind == TimeKind.Date ? CalendarText.Date(last) : CalendarText.Utc(start.WithLocal(last + new LocalTime(23, 59, 59)).CoarseInstant))}");
                break;
        }

        return string.Join(';', parts);
    }

    /// <exception cref="ProviderException">The service has no words for this rule.</exception>
    public static JsonObject ToJson(RecurrenceSpec recurrence, EventTime start, string zone)
    {
        if (recurrence is not { Pattern: { } pattern, Range: { } range, ExtraDates.Count: 0, HasUnsupportedParts: false })
        {
            throw new ProviderException(ProviderErrorKind.Rejected, "The service cannot store such a repetition.");
        }

        var days = new JsonArray([.. pattern.DaysOfWeek.Select(day => (JsonNode)Days[(int)day])]);
        var json = new JsonObject { ["interval"] = pattern.Interval };
        void Add(string type, params (string Name, JsonNode? Value)[] members)
        {
            json["type"] = type;
            foreach (var (name, value) in members)
            {
                json[name] = value;
            }
        }

        var position = pattern.Position is { } wanted ? Positions[wanted == WeekPosition.Last ? 0 : (int)wanted + 1] : "first";
        switch (pattern.Type)
        {
            case RecurrencePatternType.Daily:
                Add("daily");
                break;
            case RecurrencePatternType.Weekly:
                Add("weekly", ("daysOfWeek", days), ("firstDayOfWeek", Days[(int)pattern.FirstDayOfWeek]));
                break;
            case RecurrencePatternType.MonthlyOnDay:
                Add("absoluteMonthly", ("dayOfMonth", pattern.DayOfMonth ?? start.Date.Day));
                break;
            case RecurrencePatternType.MonthlyOnWeekday:
                Add("relativeMonthly", ("daysOfWeek", days), ("index", position));
                break;
            case RecurrencePatternType.YearlyOnDate:
                Add("absoluteYearly", ("dayOfMonth", pattern.DayOfMonth ?? start.Date.Day), ("month", pattern.Month ?? start.Date.Month));
                break;
            default:
                Add("relativeYearly", ("daysOfWeek", days), ("index", position), ("month", pattern.Month ?? start.Date.Month));
                break;
        }

        var end = new JsonObject { ["startDate"] = LocalDatePattern.Iso.Format(start.Date), ["recurrenceTimeZone"] = zone };
        if (range.Count is { } count)
        {
            (end["type"], end["numberOfOccurrences"]) = ("numbered", count);
        }
        else if (range.Until is { } until)
        {
            (end["type"], end["endDate"]) = ("endDate", LocalDatePattern.Iso.Format(until));
        }
        else
        {
            end["type"] = "noEnd";
        }

        return new() { ["pattern"] = json, ["range"] = end };
    }
}
