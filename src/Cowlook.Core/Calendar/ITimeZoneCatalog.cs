using NodaTime;

namespace Cowlook.Core.Calendar;

/// <summary>The time zones of the server. Everything comes from the database that ships with NodaTime.</summary>
public interface ITimeZoneCatalog
{
    /// <summary>
    /// Finds a zone in the order of architecture/09, 14.2: IANA id or alias, Windows name, the definition in the object,
    /// a fixed offset.
    /// </summary>
    /// <param name="embeddedDefinition">The VTIMEZONE of the object, if there is one.</param>
    ZoneResolution Resolve(string? sourceZoneId, string? embeddedDefinition);

    /// <returns>Null if Windows has no name for the zone.</returns>
    string? ToWindowsName(string ianaId);

    /// <summary>Builds a VTIMEZONE that is right from the given instant on.</summary>
    /// <exception cref="ArgumentException">The id is unknown.</exception>
    string BuildVTimeZone(string ianaId, Instant earliest);

    /// <summary>Changes with the time-zone database. Stored occurrences are then built again.</summary>
    string DataVersion { get; }
}
