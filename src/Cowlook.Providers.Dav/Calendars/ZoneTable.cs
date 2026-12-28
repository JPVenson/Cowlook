using System.Text;
using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav.Text;

namespace Cowlook.Providers.Dav.Calendars;

/// <summary>The zones one calendar object refers to.</summary>
internal sealed class ZoneTable(ContentComponent calendar, ITimeZoneCatalog catalog)
{
    /// <summary>Definitions of the object that are evaluated. Everybody needs one or two, an attacker brings hundreds.</summary>
    private const int MaxDefinitions = 10;

    private readonly Dictionary<string, ZoneResolution> _zones = new(StringComparer.Ordinal);
    private int _definitions;

    public bool HasFallback => _zones.Values.Any(zone => zone.Source == ZoneSource.FixedOffsetFallback);

    /// <summary>Reads the first value of a line that holds a date or a time.</summary>
    public EventTime? ReadTime(ContentLine? line) => line is null ? null : ReadTime(line, line.Value);

    /// <summary>Reads all values of a line such as EXDATE or RDATE. Of a period only the start counts.</summary>
    public IEnumerable<EventTime> ReadTimes(ContentLine line) =>
        line.Value.Split(',').Select(value => ReadTime(line, value.Split('/')[0])).OfType<EventTime>();

    private EventTime? ReadTime(ContentLine line, string value)
    {
        var id = line.Parameter("TZID");
        return string.IsNullOrWhiteSpace(id) ? CalendarValues.ReadTime(value, null) : CalendarValues.ReadTime(value, Find(id), id);
    }

    private ZoneResolution Find(string id)
    {
        if (_zones.TryGetValue(id, out var known))
        {
            return known;
        }

        var definition = calendar.Components.FirstOrDefault(item => item.Name == "VTIMEZONE"
            && string.Equals(item.Find("TZID")?.Value.Trim().Trim('"'), id.Trim(), StringComparison.OrdinalIgnoreCase));
        var resolution = catalog.Resolve(id, null);
        if (resolution.Source == ZoneSource.FixedOffsetFallback && definition is not null && _definitions++ < MaxDefinitions)
        {
            resolution = catalog.Resolve(id, ToText(definition));
        }

        return _zones[id] = resolution;
    }

    private static string ToText(ContentComponent component)
    {
        var result = new StringBuilder();
        Append(component);
        return result.ToString();

        void Append(ContentComponent item)
        {
            result.Append(item.BeginRaw).Append('\n');
            foreach (var node in item.Nodes)
            {
                if (node is ContentLine line)
                {
                    result.Append(line.Raw).Append('\n');
                }
                else
                {
                    Append((ContentComponent)node);
                }
            }

            result.Append("END:").Append(item.Name).Append('\n');
        }
    }
}
