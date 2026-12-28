using Cowlook.Core.Calendar;

namespace Cowlook.Persistence.Entities;

/// <summary>cache.calendar_object: one resource of the server, its text unchanged. Its id is the id of the event or task.</summary>
internal sealed class CalendarObjectEntity
{
    public required Guid AccountId { get; init; }
    public required Guid Id { get; init; }
    public required Guid CalendarId { get; set; }
    public required string RemoteKey { get; set; }
    public string? RemoteVersion { get; set; }
    public required string Raw { get; set; }
    public string? Uid { get; set; }
    public bool IsTask { get; set; }
    public ParseStatus Status { get; set; }
    public bool IsRecurring { get; set; }
    public DateTimeOffset? FirstStart { get; set; }

    /// <summary>Null for a series without an end.</summary>
    public DateTimeOffset? SeriesEnd { get; set; }

    /// <summary>Up to where the occurrences of a series are stored. Null if all of them are.</summary>
    public DateTimeOffset? ExpandedUntil { get; set; }

    /// <summary>Which version of the code and of the time zones made the items and occurrences.</summary>
    public required string IndexedWith { get; set; }
    public long Change { get; set; }

    /// <summary>The series is being divided at this occurrence. Null almost always.</summary>
    public string? SplitKey { get; set; }

    /// <summary>The id of the new series.</summary>
    public Guid? SplitInto { get; set; }
    public AccountEntity? Account { get; init; }
}
