using NodaTime;
using NodaTime.TimeZones;

namespace Cowlook.Core.Calendar;

/// <summary>A start, an end or a due time with its kind. The factories guarantee that kind, zone and instant belong together.</summary>
public sealed record EventTime
{
    private EventTime(
        TimeKind kind, LocalDateTime local, LocalDateTime nominal, DateTimeZone? zone, Instant? instant, string? sourceZoneId,
        ZoneSource zoneSource)
    {
        Kind = kind;
        Local = local;
        Nominal = nominal;
        Zone = zone;
        Instant = instant;
        SourceZoneId = sourceZoneId;
        ZoneSource = zoneSource;
    }

    public TimeKind Kind { get; }

    /// <summary>The wall-clock value: in UTC for <see cref="TimeKind.Utc"/>, midnight for <see cref="TimeKind.Date"/>.</summary>
    public LocalDateTime Local { get; }

    /// <summary>
    /// The value as it was written. It differs from <see cref="Local"/> only if the zone skips it. A series recurs at this
    /// time, not at the one it was moved to for a single day.
    /// </summary>
    public LocalDateTime Nominal { get; }

    /// <summary>
    /// Only for <see cref="TimeKind.Zoned"/>. Its id is an IANA id unless <see cref="ZoneSource"/> is
    /// <see cref="ZoneSource.EmbeddedDefinition"/> or <see cref="ZoneSource.FixedOffsetFallback"/>.
    /// </summary>
    public DateTimeZone? Zone { get; }

    /// <summary>Only for <see cref="TimeKind.Utc"/> and <see cref="TimeKind.Zoned"/>.</summary>
    public Instant? Instant { get; }

    /// <summary>The identifier found in the payload.</summary>
    public string? SourceZoneId { get; }

    public ZoneSource ZoneSource { get; }

    public LocalDate Date => Local.Date;

    /// <summary>
    /// The instant for <see cref="TimeKind.Utc"/> and <see cref="TimeKind.Zoned"/>, otherwise the local value read as UTC.
    /// Good for sorting and for a coarse window, not for display.
    /// </summary>
    public Instant CoarseInstant => Instant ?? Local.InUtc().ToInstant();

    public static EventTime Utc(Instant instant) =>
        new(TimeKind.Utc, instant.InUtc().LocalDateTime, instant.InUtc().LocalDateTime, null, instant, null, ZoneSource.None);

    /// <summary>
    /// A local time the zone skips moves forward by the length of the gap, one that exists twice is the first one
    /// (RFC 5545, 3.3.5).
    /// </summary>
    public static EventTime Zoned(
        LocalDateTime local, DateTimeZone zone, string? sourceZoneId = null, ZoneSource zoneSource = ZoneSource.Tzdb)
    {
        var resolved = local.InZone(zone, Resolvers.LenientResolver);
        return new(TimeKind.Zoned, resolved.LocalDateTime, local, zone, resolved.ToInstant(), sourceZoneId ?? zone.Id, zoneSource);
    }

    public static EventTime Floating(LocalDateTime local) =>
        new(TimeKind.Floating, local, local, null, null, null, ZoneSource.None);

    public static EventTime AllDay(LocalDate date) =>
        new(TimeKind.Date, date.AtMidnight(), date.AtMidnight(), null, null, null, ZoneSource.None);

    /// <summary>The same kind and zone with another wall-clock value.</summary>
    public EventTime WithLocal(LocalDateTime local) => Kind switch
    {
        TimeKind.Utc => Utc(local.InUtc().ToInstant()),
        TimeKind.Zoned => Zoned(local, Zone!, SourceZoneId, ZoneSource),
        TimeKind.Floating => Floating(local),
        _ => AllDay(local.Date)
    };

    /// <summary>The same kind and zone at another instant. For floating times and dates the instant is read as UTC.</summary>
    public EventTime WithInstant(Instant instant)
    {
        if (Kind != TimeKind.Zoned)
        {
            return WithLocal(instant.InUtc().LocalDateTime);
        }

        var local = instant.InZone(Zone!).LocalDateTime;
        return new(TimeKind.Zoned, local, local, Zone, instant, SourceZoneId, ZoneSource);
    }

    /// <summary>Adds weeks and days in wall-clock time and the rest as exact time (RFC 5545, 3.3.6).</summary>
    public EventTime Plus(Period duration)
    {
        var days = WithLocal(Nominal.PlusWeeks(duration.Weeks).PlusDays(duration.Days));
        var exact = Duration.FromHours(duration.Hours) + Duration.FromMinutes(duration.Minutes) + Duration.FromSeconds(duration.Seconds);
        return exact == Duration.Zero ? days : days.WithInstant(days.CoarseInstant + exact);
    }

    /// <summary>The instant at which this time begins for somebody who looks at it in the given zone.</summary>
    public Instant ToInstant(DateTimeZone displayZone) => Kind switch
    {
        TimeKind.Date => displayZone.AtStartOfDay(Date).ToInstant(),
        TimeKind.Floating => Local.InZone(displayZone, Resolvers.LenientResolver).ToInstant(),
        _ => Instant!.Value
    };
}
