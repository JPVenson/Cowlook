using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav.Text;
using NodaTime;
using NodaTime.TimeZones;

namespace Cowlook.Providers.Dav.Zones;

/// <summary>Finds zones in the database of NodaTime (architecture/09, 14.2).</summary>
internal sealed partial class TimeZoneCatalog(TimeProvider clock) : ITimeZoneCatalog
{
    private const int MaxCachedDefinitions = 256;

    private static readonly TzdbDateTimeZoneSource Source = TzdbDateTimeZoneSource.Default;

    private static readonly Dictionary<string, string> Ids =
        Source.GetIds().ToDictionary(id => id, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, string> WindowsNames =
        new(Source.WindowsMapping.PrimaryMapping, StringComparer.OrdinalIgnoreCase);

    // The same few definitions come with every invitation of an Exchange server.
    private readonly ConcurrentDictionary<string, DateTimeZone?> _definitions = new(StringComparer.Ordinal);

    public string DataVersion => DateTimeZoneProviders.Tzdb.VersionId;

    public ZoneResolution Resolve(string? sourceZoneId, string? embeddedDefinition)
    {
        var id = sourceZoneId?.Trim().Trim('"') ?? "";
        if (FindIana(id) is { } known)
        {
            return new(known, ZoneSource.Tzdb);
        }

        if (WindowsNames.TryGetValue(id, out var windowsZone))
        {
            // The mapping still uses old names, such as Asia/Calcutta.
            return new(DateTimeZoneProviders.Tzdb[Source.CanonicalIdMap[windowsZone]], ZoneSource.WindowsName);
        }

        if (embeddedDefinition is not null && FindDefinition(embeddedDefinition) is { } embedded)
        {
            return new(embedded, ZoneSource.EmbeddedDefinition);
        }

        return new(DateTimeZone.ForOffset(ReadOffset(id)), ZoneSource.FixedOffsetFallback);
    }

    public string? ToWindowsName(string ianaId) =>
        Source.TzdbToWindowsIds.TryGetValue(ianaId, out var name)
        || (Source.CanonicalIdMap.TryGetValue(ianaId, out var canonical) && Source.TzdbToWindowsIds.TryGetValue(canonical, out name))
            ? name
            : null;

    public string BuildVTimeZone(string ianaId, Instant earliest) =>
        ContentDocument.Create(BuildComponent(ianaId, earliest)).Write();

    public static ContentComponent BuildComponent(string ianaId, Instant earliest)
    {
        var zone = DateTimeZoneProviders.Tzdb.GetZoneOrNull(ianaId)
            ?? throw new ArgumentException($"'{ianaId}' is no known time zone.", nameof(ianaId));
        return ZoneDefinitionWriter.Write(zone, ianaId, earliest);
    }

    /// <summary>
    /// Also understands global ids such as <c>/freeassociation.sourceforge.net/Tzfile/Europe/Berlin</c>, whose last parts
    /// are the IANA id.
    /// </summary>
    private static DateTimeZone? FindIana(string id)
    {
        var isGlobal = id.StartsWith('/');
        while (!Ids.ContainsKey(id))
        {
            var slash = id.IndexOf('/', StringComparison.Ordinal);
            if (!isGlobal || slash < 0)
            {
                return null;
            }

            id = id[(slash + 1)..];
        }

        return DateTimeZoneProviders.Tzdb[Ids[id]];
    }

    private DateTimeZone? FindDefinition(string text)
    {
        if (_definitions.Count > MaxCachedDefinitions)
        {
            _definitions.Clear();
        }

        return _definitions.GetOrAdd(text, definition =>
        {
            var document = ContentDocument.Read(definition, ParseLimits.Mail, out _);
            if (document?.Root.Components.FirstOrDefault(item => item.Name == "VTIMEZONE") is not { } component)
            {
                return null;
            }

            return component.Find("X-LIC-LOCATION") is { } location && FindIana(location.Value) is { } known
                ? known
                : EmbeddedZone.Read(component, clock);
        });
    }

    /// <summary>Reads an offset from names such as <c>UTC+01:00</c> or <c>(GMT-05:00) Eastern Time</c>.</summary>
    private static Offset ReadOffset(string id)
    {
        if (OffsetName().Match(id) is not { Success: true } match)
        {
            return Offset.Zero;
        }

        var hours = int.Parse(match.Groups[2].ValueSpan, CultureInfo.InvariantCulture);
        var minutes = match.Groups[3].Success ? int.Parse(match.Groups[3].ValueSpan, CultureInfo.InvariantCulture) : 0;
        if (hours > 14)
        {
            return Offset.Zero;
        }

        var offset = Offset.FromSeconds((hours * 3600) + (minutes * 60));
        return match.Groups[1].Value == "-" ? -offset : offset;
    }

    [GeneratedRegex(@"^\(?(?:UTC|GMT)?\s*([+-])(\d{1,2})(?::?(\d{2}))?(?:\)|\s|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OffsetName();
}
