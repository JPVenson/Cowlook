using System.Globalization;
using Cowlook.Core.Calendar;

namespace Cowlook.Core.Repositories;

/// <summary>A time as the store keeps it.</summary>
/// <param name="Local"><c>yyyy-MM-ddTHH:mm:ss</c>, midnight for a day.</param>
/// <param name="Zone">Null unless the kind is <see cref="TimeKind.Zoned"/>.</param>
/// <param name="Coarse">The instant. For a day or a floating time the local value read as UTC.</param>
/// <param name="SourceZone">The name of the zone in the object, if it is another one.</param>
public sealed record CalendarTimeDto(TimeKind Kind, string Local, string? Zone, DateTimeOffset Coarse, string? SourceZone)
{
    public const string LocalFormat = "uuuu-MM-dd'T'HH:mm:ss";

    public static CalendarTimeDto From(EventTime time) => new(time.Kind, time.Local.ToString(LocalFormat, CultureInfo.InvariantCulture),
        time.Zone?.Id, time.CoarseInstant.ToDateTimeOffset(), time.SourceZoneId == time.Zone?.Id ? null : time.SourceZoneId);

    /// <summary>Whether <see cref="Coarse"/> becomes an instant only for somebody in a certain zone.</summary>
    public bool IsLocal => Kind is TimeKind.Date or TimeKind.Floating;
}
