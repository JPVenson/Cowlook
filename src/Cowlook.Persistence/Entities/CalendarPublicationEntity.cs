namespace Cowlook.Persistence.Entities;

/// <summary>core.calendar_publication: a calendar that others can read at a secret address.</summary>
internal sealed class CalendarPublicationEntity
{
    public required Guid AccountId { get; init; }
    public required Guid CalendarId { get; init; }
    public required byte[] SecretHash { get; init; }
    public required byte[] ProtectedSecret { get; init; }
    public required string Detail { get; init; }
    public required string Language { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ReadAt { get; set; }
    public AccountEntity? Account { get; init; }
}
