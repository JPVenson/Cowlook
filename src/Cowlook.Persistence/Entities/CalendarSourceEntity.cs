using Cowlook.Core.Calendar;

namespace Cowlook.Persistence.Entities;

/// <summary>core.calendar_source: calendars from the web or from another server that a person has added.</summary>
internal sealed class CalendarSourceEntity
{
    public required Guid AccountId { get; init; }
    public required Guid Id { get; init; }
    public required CalendarSourceKind Kind { get; init; }
    public required string Name { get; set; }
    public required string Host { get; set; }
    public string? UserName { get; set; }
    public required byte[] ProtectedAccess { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ReadAt { get; set; }
    public DateTimeOffset? TriedAt { get; set; }
    public required DateTimeOffset NextAt { get; set; }
    public int Failures { get; set; }
    public string? Problem { get; set; }
    public AccountEntity? Account { get; init; }
}
